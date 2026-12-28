# 37 – Authorization Code Flow with PKCE

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/authorization-code-flow` |
| **Depends on** | 33, 34, 35, 38 |
| **Unlocks** | – |
| **arc42** | [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [6.1](../../arc42/06-runtime-view.md), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md), [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md) |

## Goal
Users get their access token through the OAuth 2.0 authorization code flow with PKCE. The IdP no longer supports the `password` grant for anybody.

## Decisions (made by the product owner, do not reopen)
- The login form stays the Angular page `/login`. The IdP does not get a page of its own.
- The session stays as it is: 60 minutes, then the user enters the password again. No refresh tokens.
- "Sign out" also ends the session at the IdP, so the next sign-in asks for the password.
- The recruiter token of the security demos ([demo.md](../../demo.md), part 6) comes from a small script that uses the new flow.
- Asking directly for a token for the MCP server (`password` grant with `resource`) is removed without a replacement. Only the assistant uses the MCP server, through token exchange.

## Scope
- In: the authorization endpoint, a sign-in and a sign-out endpoint with a session cookie in the IdP, the app as a registered public client, single-use codes, the sign-in of the app, the demo script, removal of the `password` grant and of the direct MCP token, tests, arc42, one ADR.
- Out: refresh tokens, ID tokens and the `openid` scope, a consent page, OpenID Connect logout, revocation of access tokens, external MCP clients, the content of the access token, `client_credentials` and token exchange, any change in the API, the MCP server's code and the agent.

## The new sign-in

```mermaid
sequenceDiagram
    actor U as User
    participant App as ClippyJobsApp
    participant IdP as IdentityProvider

    U->>App: opens a protected page or "Sign in"
    App->>App: create code_verifier and state, keep them in sessionStorage
    App->>IdP: browser goes to GET /connect/authorize (code_challenge, state, redirect_uri)
    alt no session cookie
        IdP-->>App: 302 /login?returnUrl=<this authorize request>
        U->>App: login + password
        App->>IdP: POST /account/login (JSON)
        alt valid
            IdP-->>App: 204, session cookie
            App->>IdP: browser goes to returnUrl
        else invalid
            IdP-->>App: 401 (generic message, the form stays open)
        end
    end
    IdP-->>App: 302 /auth/callback?code&state
    App->>App: compare state
    App->>IdP: POST /connect/token (code, code_verifier)
    IdP-->>App: 200 access_token (the same JWT as today)
```

What this improves and what it does not: the token endpoint no longer accepts passwords, a code is useless without the verifier, only registered addresses receive a code, and a second tab signs in without a password. Because the login form stays in the app, **the app still sees the password**. The ADR must say so and not claim the opposite.

## Background: what the code does today
Paths are relative to the repository root; `IdP` stands for `ClippyJobsApi/src/ClippyJobs.IdentityProvider`.

| Place | Today | Consequence |
|---|---|---|
| `IdP.Api/OpenIddictSetup.cs` | `password`, `client_credentials` and token exchange; anonymous clients; token storage off | The app must become a known client. Codes need storage (see the trap below) |
| `IdP.Infrastructure/Clients/OpenIddictClientDirectory.cs`, `IdpOptions` | Creates only confidential clients with a secret | A public client needs its own shape: no secret, redirect addresses |
| `IdP.Infrastructure/DependencyInjection.cs` | `AddIdentityCore`, no cookie on purpose; the migrator calls the same method | Add the cookie in the IdP host only |
| `ClippyJobs.Common/HostingExtensions.cs` | Forwards only the client address, not the prefix or the scheme | The IdP does not know that the browser sees it under `/idp`, so `returnUrl` needs a configured prefix |
| `IdP.Application/Tokens/`, `IdP.Api/Endpoints/TokenRequestMapper.cs` | `password` with an optional `resource` | Both go |
| `IdP.Api/Endpoints/TokenRateLimits.cs` | The strict limit `Token` protects against guessing passwords | Passwords now arrive at the sign-in endpoint, so it needs the strict limit |
| `ClippyJobsApp/src/app/core/auth/auth.service.ts` | `login()` posts the password to the token endpoint; no client id | Becomes the start and the end of the code flow |
| `docker-compose.yml` | `Idp__Token__Resources__0__*` and exchange rule `Clients__2__Exchange__1__*` serve only the direct MCP token | Both go. Rule `Exchange__0` serves the assistant and stays |
| `tests/ClippyJobs.IdentityProvider.Tests/TokenResponse.cs` | Helper that gets user tokens with the `password` grant | Many tests use it; replace it by one helper for the code flow |

## Checked with OpenIddict 7.9.0
A throwaway server with the version used here gave these results:

| Question | Result |
|---|---|
| Can a code be redeemed twice when token storage is off, as today? | **Yes, both calls return a token.** |
| The same with storage only for codes (step 3)? | No, the second call gives `invalid_grant`. The table holds one row per code and none for access tokens |
| Do `client_credentials` and token exchange still work then? | Yes. A token from the code flow is accepted as the subject token |
| Request without PKCE, with the method `plain`, or with an unknown `redirect_uri` | `400` from the IdP and no redirect |
| Does the token keep the lifetime that was set when the code was made? | Yes |
| What is new in the access token? | `client_id` and `oi_prst`, both with the id of the client. No ID token without the `openid` scope |

## Recipe

### Decision record
0. New ADR "Authorization code flow with PKCE for users" with the next free number, listed in arc42 9, with the decisions above. Consequences: (+) and limits as described under [the new sign-in](#the-new-sign-in); (−) one table row per sign-in. Rejected: a login page in the IdP (it would keep the password away from the app, but needs a second user interface with its own styles and translations), refresh tokens (need storage of all tokens, rotation and more code), an OpenID Connect library in the app (step 9). Add notes to ADR-005 (grants) and ADR-019 (direct MCP token removed; the authorization endpoint now exists).

### Identity provider (application test-first)
1. **Client of the app.** A public client `clippyjobs-app` from the configuration, with its redirect addresses. Allowed: authorization and token endpoints, the code grant, the response type `code`; nothing else. Extend `Client` and `IdpOptions` for this. Start-up fails for a public client with a secret or without a redirect address, and for a confidential client without a secret. A client id stays required on every request: remove `AcceptAnonymousClients()`.
2. **Server.** Allow the code flow and require PKCE. **Trap:** OpenIddict also accepts the method `plain`; remove it from `CodeChallengeMethods`. Code lifetime: 1 minute.
3. **Single-use codes.** Remove `DisableTokenStorage()` and turn off the table entry for access tokens in a handler of `GenerateTokenContext` (`CreateTokenEntry = false` when `TokenType` is the access token). Authorisation storage stays off. The table `idp.OpenIddictTokens` exists already. Delete old codes with `IOpenIddictTokenManager.PruneAsync` when the IdP starts; no scheduler and no new package. **Trap:** without this step everything seems to work, but a code can be used twice. The test for it is mandatory.
4. **Session cookie.** A cookie scheme in the IdP host: `HttpOnly`, `SameSite=Strict`, `Secure`, a session cookie of the browser, valid for the user token lifetime (60 minutes) and not extended by use. Set `Secure` to `Always`, not to depend on the request. It holds the user's id and roles.
5. **Sign-in and sign-out** (`/account/login`, `/account/logout`, both `POST`):
   - Sign-in takes JSON only, which keeps forms of other sites out, uses `IUserDirectory` as today and answers `204` with the cookie, or `401` with one generic message for an unknown login and a wrong password. It never logs the password.
   - Sign-out deletes the cookie and always answers `204`.
6. **Authorization endpoint** (`GET /connect/authorize`):
   - With a session: issue the code for the user with the claims of today. The access token gets **the rest of the session** as its lifetime. **Trap:** a full 60 minutes here would let a second tab that opens at minute 59 stay signed in until minute 119.
   - Without a session: redirect to the configured sign-in page with `returnUrl` = public prefix of the IdP + path + query. Both values are configuration, the IdP stays domain-agnostic.
7. **Token endpoint.** It handles `authorization_code`: OpenIddict has checked the code, the client, the redirect address and the verifier, and the endpoint issues the token from the principal of the code. Remove `password` and the `resource` support: `TokenGrantType.Password`, `ForPassword`, `IdpResourceOptions`, `ForUserAndResource`, the validation at start-up and the resource registration.
8. **Rate limits.** A policy `SignIn` for the sign-in endpoint with the values of `Token` today (10, then 1 per 30 s per client address) and variables like the other policies. `Token` stays on the token endpoint.

### App
9. **`AuthService`** without a new package. **Why no library:** the discovery document of the IdP does not fit the browser (the issuer is the internal address, and the endpoints lack the prefix `/idp`), so it would need manual settings, and we need neither ID tokens nor refresh tokens. What remains is little code.
   - Start: create `state` and a random verifier, keep both in `sessionStorage`, compute the challenge with `crypto.subtle` (S256) and send the browser to the authorization endpoint. **Trap:** this is a navigation, not an `HttpClient` call.
   - **Trap:** browsers offer `crypto.subtle` only on HTTPS and on `localhost`. The system is served over HTTPS ([task 38](38-https-only.md)) and `ng serve` on `localhost`, so it is there; if it is missing anyway, show a clear message and never fall back to `plain`.
   - Token storage, the expiry timer and the roles do not change.
10. **Page `/auth/callback`:** compare `state`, delete the stored values, redeem the code once, open the home page of the role. Replace the history entry, so that "Back" does not return to a used code. An `error`, a wrong or missing `state` or a refused code shows a message with a link to sign in again; no automatic retry, because it could loop.
11. **Page `/login`:** same look and texts. After `204` it sends the browser to `returnUrl`. Without `returnUrl` (a bookmark, the guards, the sign-out) it starts the flow itself. **Trap:** accept only a `returnUrl` of the same origin with exactly the path `/idp/connect/authorize`; anything else would make the page an open redirect.
12. **Sign-out** calls the IdP first and then drops the token. If the call fails, drop the token anyway and tell the user that the browser may still be signed in.
    - A `401` from the API calls it too. An expired token does not (changed in the review: its session has ended as well, and the call would end a newer session of another tab). **Trap:** an account without a role of the app must call it as well. Otherwise `/login` finds the cookie, gets a new code and ends in the same refusal for 60 minutes.
    - Another tab keeps its own token until it expires, as today.

### Configuration and script
13. **Compose:** the client `clippyjobs-app`, the sign-in page (`/login`) and the public prefix (`/idp`). Redirect addresses: `https://localhost:8443/auth/callback` and `http://localhost:4200/auth/callback` for `ng serve`. **Trap:** they are compared as exact text, so `https://127.0.0.1:8443` cannot sign in. Remove `Idp__Token__Resources__0__*`, `Idp__Clients__2__Exchange__1__*` and `MCP_DIRECT_TOKEN_LIFETIME_MINUTES`; update `.env.example`. An existing `.env` needs no change. nginx and its content security policy need none either.
14. **`scripts/get-token.sh <login> <password>`** (bash, `curl`, `openssl`) prints the access token: verifier and challenge, sign-in with a cookie file, authorization request, code from the `Location` header, token request. `curl` checks the certificate with the CA of [task 38](38-https-only.md). The script deletes the cookie file at the end. `docs/demo.md` part 6 uses it for `RECRUITER_TOKEN`; `AGENT_TOKEN` does not change.

### Docs
15. arc42: 3.2 (SPA → IdP), 5.4 (endpoints, clients, storage of codes; remove "Password grant with a resource"), 5.5 (sign-in, callback), 6.1 (sequence above), 7.2 (new and removed variables), 8.3, 8.4.4 (`SignIn`), 8.4.7 and 8.5 (threats: stolen code, open redirect, sign-in from another site), 9, 11.2 (D1, and D11, whose text about token storage changes). README (section MCP server), `docs/demo.md`, `docs/analysis/README.md` (baseline, status). At the end search for `password grant`, `grant_type=password`, `` `password` ``, `Resources__`, `MCP_DIRECT` and `anonymous clients`; earlier task files keep their history.

## Acceptance Criteria
- [x] `recruiter` and `auditor` sign in on `/login` and reach their area as today, in English and Polish.
- [x] The `password` grant is refused with `unsupported_grant_type`, and the discovery document does not list it.
- [x] A code works once, for one minute, only with its verifier, its client and its redirect address. A request without PKCE or with `plain` is refused.
- [x] 60 minutes after the password was entered every tab is signed out, and the next sign-in asks for the password.
- [x] After "Sign out" the sign-in page asks for the password, and another user can sign in in the same browser.
- [x] A second tab opens the area of the signed-in user without a password.
- [x] An account without a role of the app gets the message and can sign in with another account at once.
- [x] A foreign `returnUrl` is never opened.
- [x] An unknown login and a wrong password give the same answer, and each verifies exactly one hash. Too many attempts give `429` with the message of today.
- [x] A token for the MCP server can be obtained only by token exchange. The API, the MCP server and the agent work without a code change.
- [x] `idp.OpenIddictTokens` holds only codes.
- [ ] The commands of part 6 of the demo work as written. (Checked: the new command for `RECRUITER_TOKEN`. Not run again: the unchanged ones that read `.env`.)
- [x] The upgrade needs no change in an existing `.env` and no step for the user.

## Tests
- Application: the lifetime of the token as the rest of the session; provisioning of public and confidential clients and the refused configurations.
- IdP integration (SQL Server): the whole flow with the same claims as before; every refusal of the third criterion, **the second use of a code** included; no session → redirect with the right `returnUrl`; the attributes of the cookie; a form instead of JSON is refused; sign-out; the `SignIn` limit; no rows for access tokens; pruning; `client_credentials` and token exchange unchanged. The tests of the direct MCP token go.
- Angular: the challenge against the example in RFC 7636 (appendix B); start, callback (success, wrong `state`, `error`, refused code), `returnUrl` (valid, other origin, other path, missing), sign-out with a failed call, the account without a role, no `crypto.subtle`.
- Compose stack in a browser: both users, sign-out and switching the user, a second tab, the "Back" button after the sign-in, and the script.
- Not possible without the model key: an assistant answer. Token exchange itself is covered by the integration tests.
