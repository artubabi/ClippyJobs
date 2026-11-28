# 06 – Identity Provider and Authorisation

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/identity-provider-auth` |
| **Depends on** | 04, 05 |
| **Unlocks** | 07 |
| **arc42** | [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [6.1](../../arc42/06-runtime-view.md#61-recruiter-sign-in), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md) |

## Goal
A separate, domain-agnostic OpenIddict IdP issues RS256 JWTs with the role claims of configured users and clients. The API enforces the `Recruiter` and `Agent` policies with an authenticated-by-default fallback, and the recruiter can sign in to the app.

## Scope
- In: IdP projects and container, `idp` schema scripts, JWT validation and policies in the API, Angular login, token storage, guard and interceptor, nginx `/idp/` proxy.
- Out: agent-side token retrieval (task 13), user management UI.

## Recipe

### IdP (separate host, no reference to Core)
1. Projects (arc42 5.4): `ClippyJobs.IdentityProvider.Api` (host) and `ClippyJobs.IdentityProvider.Infrastructure`, later cut into Domain, Application, Infrastructure and Api by [task 26](26-identity-provider-layering.md). Use the shared hosting library from task 03 (Serilog, correlation id, `ErrorHandlingMiddleware`).
2. **No domain concepts:** the code must not contain the words `Recruiter` or `Agent`. Users and clients are generic, and roles are strings from configuration.
3. **Data** in schema `idp`:
   - `IdpDbContext` (`HasDefaultSchema("idp")`) with `Users` (`Id`, `Login`, `PasswordHash`), `UserRoles` (`UserId`, `Role`) and the OpenIddict entities (`options.UseOpenIddict()`),
   - DbUp script `Scripts/Idp/0002_create_identity_tables.sql` in `ClippyJobs.DbMigrator`. Generate it once from the EF model (`dbContext.Database.GenerateCreateScript()` in a throwaway test) and commit it as SQL, without EF migrations.
4. **Password hashing:** `PasswordHasher<TUser>` from `Microsoft.Extensions.Identity.Core` (part of the ASP.NET Core shared framework, PBKDF2, constant-time verification). Console helpers `dotnet run -- hash <value>` (hash for `.env`) and `dotnet run -- generate-key` (signing key for `.env`).
5. **Provisioning at start-up** (hosted service, idempotent): upsert the users from `Idp:Users` (login, password hash, roles) and register or update the OpenIddict applications from `Idp:Clients` (client id, secret, roles stored as application properties).
6. **OpenIddict server:**
   - `AddOpenIddict().AddCore(o => o.UseEntityFrameworkCore().UseDbContext<IdpDbContext>())`,
   - `.AddServer()`: token endpoint `/connect/token`, `AllowPasswordFlow()`, `AcceptAnonymousClients()`, `AllowClientCredentialsFlow()`, `AddSigningKey(RSA from Idp:SigningKeyPem)`, `DisableAccessTokenEncryption()` and `AddEphemeralEncryptionKey()` (OpenIddict requires an encryption key even though only access tokens are issued), `DisableTokenStorage()`, access token lifetimes per arc42 8.3, issuer from `Idp:Issuer`,
   - `.UseAspNetCore().EnableTokenEndpointPassthrough()`, with the token request handled in a minimal API endpoint: for `password`, verify the user and add `sub` and one `role` claim per user role; for `client_credentials`, add `sub` = client id and the client's roles. Set the audience `clippyjobs-api` and the claim destinations (access token).
   - invalid credentials → `invalid_grant` with a generic message.
7. Token bucket rate limiter on `/connect/token` (policy `Token`, arc42 8.4.4).
8. `Dockerfile.idp` and the `idp` compose service (host port 5001, `depends_on: migrator: service_completed_successfully`), with `ConnectionStrings__Idp` using the `idp`-schema login and the variables from arc42 7.2. The `api` service gets `Jwt__*` and starts after `idp`.

### API
9. `AddAuthentication().AddJwtBearer()` with `Authority` = IdP (internal URL `http://idp:8080`), `Audience`, `RequireHttpsMetadata=false` only in Development or compose, `RoleClaimType = "role"`.
10. `AddAuthorization`:
    - policy `Recruiter` → `RequireRole("Recruiter")`,
    - policy `Agent` → `RequireRole("Agent")`,
    - `FallbackPolicy` → authenticated user.
11. Helper extensions for route groups: `MapRecruiterGroup(...)` → `.RequireAuthorization("Recruiter")`, `MapAgentGroup("/agent")` → `.RequireAuthorization("Agent")`, `MapPublicGroup("/public")` → `.AllowAnonymous()`.
12. `/health` and `/` stay anonymous explicitly.
13. Add `GET /me` (Recruiter) returning the roles, for the app and for tests.

### App
14. nginx: add `location ^~ /idp/` proxying to `idp:8080` with the prefix stripped, like `/api/`.
15. `AuthService`: `login(login, password)` → `POST /idp/connect/token` (form-encoded, `grant_type=password`). Keep the token in memory plus `sessionStorage` (not `localStorage`), expose `isAuthenticated` as a signal, decode `exp` and log out on expiry.
16. `authInterceptor`: add `Authorization: Bearer` for `/api/` calls except `/api/public/`. On 401, log out and redirect to the login page.
17. `recruiterGuard` (`CanMatchFn`) on the `recruiter` route group, redirecting to `/recruiter/login`. Allow access only when the token contains the `Recruiter` role.
18. Login page (reactive form, generic translated error message, no hints about which field is wrong). Logout button in the recruiter layout.

## Acceptance Criteria
- [x] A configured user's credentials return a JWT whose signature verifies with the JWKS key and that contains the user's `role` claims.
- [x] A configured client gets a token with its roles via `client_credentials`.
- [x] The IdP code contains no domain role names. Adding a role is a configuration change only.
- [x] IdP tables exist only in the `idp` schema.
- [x] `GET /me` returns 200 with a recruiter token, 401 without a token and 403 with an agent token.
- [x] A new endpoint without an explicit policy requires authentication (fallback).
- [x] The recruiter can sign in and out in the app, and `/recruiter/*` is unreachable without signing in.
- [x] No credentials, hashes or keys in the repository.

## Tests
- IdP unit: claim building per grant type, role replacement, CLI helpers, no domain role names in the IdP code. Provisioning idempotency is tested against the real database (`ClippyJobs.IdentityProvider.Tests`).
- IdP integration (Testcontainers): password and client-credentials grants, invalid credentials, rate limit, discovery and JWKS.
- API integration: policy matrix (anonymous / recruiter / agent) on `/me` and a dummy agent endpoint, using tokens signed with a test key.
- App: `AuthService`, interceptor (header only for non-public API calls), guard, login component.
