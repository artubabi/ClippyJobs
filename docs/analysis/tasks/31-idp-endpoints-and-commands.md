# 31 – Identity Provider: Minimal Endpoint and Command Services

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/idp-endpoints-and-commands` |
| **Depends on** | 26 |
| **Unlocks** | – |
| **arc42** | [2.4](../../arc42/02-architecture-constraints.md#24-conventions), [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [ADR-014](../../arc42/adr/ADR-014-common-libraries-abstractions-and-implementation.md), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md) |

## Goal
The IdP `Api` project only maps endpoints and starts the host, like `ClippyJobs.Api` does for Core: the token endpoint calls one Application service, the command-line helpers call Application services, and the builder of the claims principal sits in Infrastructure behind a port.

## Scope
- In: `IdpCommands`, `TokenEndpoint` and `TokenPrincipal` of `ClippyJobs.IdentityProvider.Api`, the new Application services and ports, their Infrastructure adapters, tests, arc42 5.4.
- Out: **no change of behaviour** (token responses, `invalid_grant` handling and message, the timing-safe check for unknown logins, claims, lifetimes, audience, the output format of the helpers), no change to OpenIddict configuration (`OpenIddictSetup`), provisioning or the database, no new ADR (this follows [ADR-014](../../arc42/adr/ADR-014-common-libraries-abstractions-and-implementation.md); the placement is recorded in 5.4).

## Background
After [task 26](26-identity-provider-layering.md) the IdP has Domain, Application and Infrastructure, but three classes in `Api` still hold logic:
- `IdpCommands`: the `hash <password>` helper creates `IdentityPasswordHasher` directly (no DI, no port) and `generate-key` calls `RSA.Create` itself.
- `TokenEndpoint.HandleAsync` reads the OpenIddict request, branches on the grant type, calls `UserAuthenticationService`, `ClientTokenService` and `TokenGrantFactory`, builds the result and handles `invalid_grant`. That orchestration is a use case, not HTTP translation.
- `TokenPrincipal.Create` builds the `ClaimsPrincipal` and uses `OpenIddict.Abstractions` and `Microsoft.IdentityModel.Tokens`. That is why it does **not** go to `IdentityProvider.Domain`: Domain depends on `Common.Abstractions` only and has no packages (2.4, ADR-014), and Application has no persistence or protocol package (it references only the `Microsoft.Extensions` DI and options abstractions). It goes behind a port in Infrastructure, which already uses OpenIddict.

Core's endpoints are the model: a mapping extension per group (`ClippyJobsApi/src/ClippyJobs.Api/Endpoints`), handlers that take an Application service and translate its result; the API host delegates to `Core.Application` and contains no domain logic ([5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers)).

## Recipe (Application logic test-first)

### Application
1. **Token use case.** In `IdentityProvider.Application/Tokens`:
   - `TokenRequest` (grant type `Password` or `ClientCredentials`, username, password, client id),
   - the port `ITokenPrincipalFactory` with `Create(TokenGrant)` returning a `ClaimsPrincipal` (the base library type, no package),
   - `TokenResult` with two outcomes: granted (carries the principal) and invalid grant,
   - `TokenService.IssueAsync(TokenRequest, cancellationToken)`: password grant through `UserAuthenticationService` (unknown login and wrong password both give invalid grant), client credentials through `ClientTokenService`, the grant through `TokenGrantFactory`, then the principal through the port. An unsupported grant type throws `InvalidOperationException` as the endpoint does today.
   `UserAuthenticationService`, `ClientTokenService` and `TokenGrantFactory` stay as they are (small services, one use case each).
2. **Command services.** In `IdentityProvider.Application/Tools`:
   - `PasswordHashService.Hash(password)` through the `IPasswordHasher` port of Domain,
   - `SigningKeyService.GenerateConfigurationValue()` through a new port `ISigningKeyGenerator` (returns a PEM) and returns the PEM on one line with `\n` escapes, exactly as `generate-key` prints it today.

### Infrastructure
3. **Adapters.**
   - `OpenIddictTokenPrincipalFactory : ITokenPrincipalFactory`: the code of `TokenPrincipal` moved unchanged (sub and role claims, audience, access-token lifetime, destinations),
   - `RsaSigningKeyGenerator : ISigningKeyGenerator` (RSA 2048, PKCS#8 PEM, the code of `generate-key`).
4. **Registration.** `AddIdentityProviderInfrastructure` registers both. Add a lightweight `AddIdentityProviderTools()` (hasher and key generator, **no** `DbContext`, no hosted service) for the command-line path, so the helpers still start without a database.

### Api
5. **Endpoint.** Replace `TokenEndpoint` by `Endpoints/TokenEndpoints.cs` with `MapTokenEndpoints(this IEndpointRouteBuilder)` (the pattern of Core's endpoint extensions): the handler takes `HttpContext` and `TokenService`, maps the OpenIddict server request to a `TokenRequest` (a small mapper class, covered by tests), calls the service and translates the result: granted gives `Results.SignIn(principal, OpenIddict scheme)`, invalid grant gives the same `Results.Forbid` with `invalid_grant` and the same message as today. The rate limit `Token` stays on the route. `Program.cs` only composes services and calls `MapTokenEndpoints()`.
6. **Commands.** `IdpCommands` shrinks to argument dispatch (`hash <password>`, `generate-key`; command-line arguments stay `string[]`, the one exception of the *No `params`* rule): it builds a minimal service provider with `AddIdentityProviderTools()` and the Application services, calls the services and prints. Unknown arguments are still "not handled" so the host starts.
7. Delete `TokenPrincipal.cs`. The `Api` project then contains the `Program`, `OpenIddictSetup`, the endpoint mapping and the request mapper.

### Docs
8. arc42 5.4: the element table (Application: the token use case and the command services; Infrastructure: the principal factory and the key generator behind their ports; Api: endpoint mapping only) and the sentence that says the principal is built in the Api project. Check 5.1 and the glossary for names that changed. Update `docs/analysis/README.md` (layout, baseline). Task 26's text describes the state at its time and stays as it is.

## Acceptance Criteria
- [x] `ClippyJobs.IdentityProvider.Api` contains no business logic: the endpoint calls one Application service, and `IdpCommands` only dispatches to Application services.
- [x] `TokenPrincipal` is gone from Api and its code lives in `OpenIddictTokenPrincipalFactory` in Infrastructure behind `ITokenPrincipalFactory`. Domain still references no package, and Application references exactly the `Microsoft.Extensions` DI and options abstractions as packages (unchanged; an allow-list test in `IdentityProvider.Application.Tests` enforces it).
- [x] No class creates `IdentityPasswordHasher` or generates an RSA key outside Infrastructure. (`OpenIddictSetup.LoadSigningCredentials` still calls `RSA.Create()` to *load* the configured key; that is OpenIddict configuration and out of scope.)
- [x] The existing IdP integration suite passes with unchanged expectations, including the `invalid_grant` response, the claims of user and client tokens and the timing check for unknown logins.
- [x] `hash <password>` and `generate-key` print exactly what they printed before, and still run without a database.
- [x] arc42 5.4 and `docs/analysis` match the code.

## Tests
- Application (fakes for the ports): `TokenService` password grant success, wrong password, unknown login (the dummy hash is still verified), client credentials success, unsupported grant type; `PasswordHashService` (a hash that verifies); `SigningKeyService` (one line, `\n` escapes, loadable as a signing key).
- Infrastructure: `OpenIddictTokenPrincipalFactory` produces the `sub` and `role` claims, the audience, the lifetime and the access-token destination for a user grant and a client grant (the assertions of the old `TokenPrincipal` tests move here); `RsaSigningKeyGenerator` yields a valid 2048-bit PEM.
- Api: the request mapper (password grant, client credentials), the endpoint result mapping (sign-in and forbid with the same error and description), the command dispatch (`hash`, `generate-key`, unknown arguments), and the existing integration suite unchanged.
- Architecture: Domain has no package reference and Application only the `Microsoft.Extensions` DI and options abstractions (the existing tests stay, plus an allow-list test for the Application packages), and a test that the `Api` project has no reference to `IdpDbContext` or the repositories (it composes services, it does not use them).
