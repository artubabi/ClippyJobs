# 06 – Identity Provider and Authorisation

| | |
|---|---|
| **Branch** | `feature/identity-provider-auth` |
| **Depends on** | 03, 05 |
| **Unlocks** | 07 |
| **arc42** | [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [6.1](../../arc42/06-runtime-view.md#61-recruiter-sign-in), [ADR-005](../../arc42/adr/ADR-005-own-idp-jwt-rs256-jwks.md) |

## Goal
The recruiter can sign in. The IdP issues RS256 JWTs for the recruiter and the agent, and the API enforces the `Recruiter` and `Agent` policies with an authenticated-by-default fallback.

## Scope
- In: `ClippyJobs.IdentityProvider`, JWT validation and policies in the API, Angular login, token storage, guard and interceptor, nginx `/idp/` proxy.
- Out: agent-side token retrieval (task 13).

## Recipe

### IdP (`src/ClippyJobs.IdentityProvider`, minimal API)
1. Options bound from configuration (`Idp` section): `RecruiterLogin`, `RecruiterPasswordHash`, `AgentClientId`, `AgentClientSecretHash`, `SigningKeyPem`, `Issuer`, `Audience`, token lifetimes (60 min recruiter, 15 min agent).
2. `IPasswordHasher`-style service: PBKDF2 (`Rfc2898DeriveBytes.Pbkdf2`, SHA-256, ≥ 100 000 iterations, salt), hash format `pbkdf2$<iterations>$<salt>$<hash>`, verification with `CryptographicOperations.FixedTimeEquals`. Unit-test hashing and verification test-first.
3. Small console helper command (`dotnet run -- hash <value>`) or documented script that prints a hash for `.env`.
4. `POST /connect/token` (form-encoded):
   - `grant_type=password` + `username` + `password` → role `Recruiter`,
   - `grant_type=client_credentials` + `client_id` + `client_secret` → role `Agent`,
   - invalid → 400 `{"error":"invalid_grant"}` with a generic message,
   - per-IP rate limit on this endpoint (e.g. 10 attempts / 5 min).
5. Token: RS256 with the key from `SigningKeyPem`, claims `iss`, `aud`, `sub`, `role`, `exp`, `iat`, `jti`, header `kid`.
6. `GET /.well-known/jwks.json` publishing the public key (with `kid`). Optionally `/.well-known/openid-configuration` with `issuer` and `jwks_uri` so `AddJwtBearer` can use `Authority`.
7. Serilog via the extension from task 03. Never log credentials or tokens.
8. Dockerfile target and `idp` compose service (host port 5001), secrets from `.env`.

### API
9. `AddAuthentication().AddJwtBearer()` with `Authority` = IdP (internal URL `http://idp:8080`), `Audience`, `RequireHttpsMetadata=false` only in Development or compose.
10. `AddAuthorization`:
    - policy `Recruiter` → `RequireRole("Recruiter")`,
    - policy `Agent` → `RequireRole("Agent")`,
    - `FallbackPolicy` → authenticated user.
11. Helper extensions for route groups: `MapRecruiterGroup(...)` → `.RequireAuthorization("Recruiter")`, `MapAgentGroup("/agent")` → `.RequireAuthorization("Agent")`, `MapPublicGroup("/public")` → `.AllowAnonymous()`.
12. `/health` and `/` stay anonymous explicitly.
13. Add `GET /me` (Recruiter) returning the role, for the app and for tests.

### App
14. nginx: add `location ^~ /idp/` proxying to `idp:8080` with the prefix stripped, like `/api/`.
15. `AuthService`: `login(login, password)` → `POST /idp/connect/token`, keep the token in memory plus `sessionStorage` (not `localStorage`), expose `isAuthenticated` as a signal, decode `exp` and log out on expiry.
16. `authInterceptor`: add `Authorization: Bearer` for `/api/` calls except `/api/public/`. On 401, log out and redirect to the login page.
17. `recruiterGuard` (`CanMatchFn`) on the `recruiter` route group, redirecting to `/recruiter/login`.
18. Login page (reactive form, generic error message, no hints about which field is wrong). Logout button in the recruiter layout.

## Acceptance Criteria
- [ ] Valid recruiter credentials return a JWT whose signature verifies with the JWKS key.
- [ ] `GET /me` returns 200 with a recruiter token, 401 without a token and 403 with an agent token.
- [ ] A new endpoint without an explicit policy requires authentication (fallback).
- [ ] The recruiter can sign in and out in the app, and `/recruiter/*` is unreachable without signing in.
- [ ] No credentials, hashes or keys in the repository.

## Tests
- IdP unit: PBKDF2 hash/verify, token claims and lifetime per grant type.
- IdP integration: password and client-credentials grants, invalid credentials, rate limit, JWKS shape.
- API integration: policy matrix (anonymous / recruiter / agent) on `/me` and a dummy agent endpoint, using tokens signed with a test key.
- App: `AuthService`, interceptor (header only for non-public API calls), guard, login component.
