# 33 – MCP Token Validation and Exchange

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/mcp-oauth` (the analysis is on `feature/mcp-oauth-analyse`) |
| **Depends on** | 29, 30, 31, 32 |
| **Unlocks** | – |
| **arc42** | [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4.7](../../arc42/08-crosscutting-concepts.md#847-mcp-server), [8.4.8](../../arc42/08-crosscutting-concepts.md#848-ai-assistant), [8.5](../../arc42/08-crosscutting-concepts.md#85-threat-model), [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md) |

## Goal
The MCP server stops trusting and passing on an unvalidated, full-power recruiter token. It validates the token it receives (stage 1), and every hop of the assistant flow gets a read-only, audience-bound, short-lived token through token exchange (stage 2), as decided in [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md). The two stages are separate pull requests; stage 1 stands on its own.

## Pull requests
The task is delivered in steps, 2c and 2d in one pull request, each safe to merge on its own (the assistant keeps working after every one):

| PR | Content | State |
|----|---------|-------|
| 1 | Stage 1: the MCP server validates the token | Done |
| 2a | Spike and IdP: the token exchange grant, exchange rules, scopes and audiences, the `clippyjobs-api` and `clippyjobs-mcp` clients and their secrets. Nothing calls the exchange yet | Done |
| 2b | API: read-only rule for tokens with `act`, `act` in the log context. No effect until tokens carry `act` | Done |
| 2c | IdP: the `password` grant with a `resource` gives a token for the MCP audience (`clippyjobs-mcp`, `mcp:read`), so clients have a token the MCP server will accept; the `mcp` client may exchange such a direct token. Nothing uses it yet | Done |
| 2d | The switch: the API exchanges for the assistant, the MCP server takes `clippyjobs-mcp` tokens and exchanges them (port, cache), the agent text, token endpoint rate limit, remaining docs, ADR-019 Accepted. In one pull request with 2c | Done |

## Scope
- In: stage 1 (token validation and a verified rate-limit key in the MCP server), stage 2 (IdP token exchange, audiences and scopes, the API's exchange in the assistant endpoint, the MCP server's exchange and cache, the API's read-only rule for delegated tokens), tests, compose, `.env.example`, `scripts/init-env.*`, arc42, ADR status.
- Out: OAuth discovery and sign-in for external MCP clients, per-client credentials or mutual TLS instead of the service key, token revocation, unattended clients without a recruiter, any write tool. They are named in [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md#later-as-separate-decisions) and get their own tasks when taken up.
- **No change of tool behaviour:** names, descriptions, schemas and results stay as in `tool-contract.json`; a recruiter sees the same data as before.

## Background
The current flow, the five weaknesses and the decision are in [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md); the current token rules are in [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation). This task adds no second description of them. What the code looks like today:
- Before stage 1: `McpRequestGuard` checked the service key and that a bearer header exists, `RecruiterPartition` read `sub` without validating, `RecruiterTokenAccessor` kept the token for the request, and `ClippyJobsApiClient` sends it to the API. Stage 1 changed the first two (arc42 5.7 describes the current state).
- The IdP (`OpenIddictSetup`) allows the `password` and `client_credentials` grants only, has no scopes or per-client audience, and disables token storage.
- The API validates the token with `AddJwtBearer` (`Jwt__Authority`, audience `clippyjobs-api`, role claim `role`) and has the `Recruiter` and `Agent` policies.
- In compose, `mcp` is on `backend` only (like `idp`, so it can reach it) and starts after `api`.

## Recipe

### Spike (first, before any code of stage 2) – done in 2a, the result is in [ADR-019 A1](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md#assumptions)
Check [ADR-019](../../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md#assumptions) A1 against OpenIddict 7.9.0 in a throw-away test in `ClippyJobs.IdentityProvider.Tests`, and write the result into the ADR (assumptions and, if needed, the decision):
1. `AllowTokenExchangeFlow` with `DisableTokenStorage` and the ephemeral encryption key: is a signed, non-encrypted access token accepted as `subject_token`, and what happens to an expired or foreign one?
2. Can the handler add the `act` claim (from `actor_token` or set by our code), and can audience and scope be limited per client? If not, use a delegation scope instead of `act` and say so in the ADR.
3. Does a new token get the roles of the subject token only, and can its lifetime be set per request and capped at the subject token's `exp`?
4. Can the subject token's audience be restricted per client, and can a token with `act` be refused as a subject (no renewal by re-exchange)? Is `act` flat or nested after two hops?

### Stage 1: validate in the MCP server (no IdP or API change)
1. `Microsoft.AspNetCore.Authentication.JwtBearer` in the MCP server like the API: authority from `Mcp__Authority` (compose: `http://idp:8080`, `RequireHttpsMetadata` false in compose only), issuer, signature, lifetime, `role` as role claim, audience `clippyjobs-api` (still the panel token), `Recruiter` role required. A package of the same family the API already uses, so no new licence.
2. `McpRequestGuard` keeps the service key and the `/mcp` path check; the token check moves to the authentication scheme, so an invalid token is `401` with the same body and headers as today. The guard stores the token only after it has been validated, so `RecruiterTokenAccessor` keeps a validated token (implemented in the guard, which calls the authentication scheme itself so that the check runs before the rate limiter).
3. `RecruiterPartition.KeyFor` uses the verified `sub` (`sub:<id>`) and `unidentified` stays for requests without a valid token. The comment about the forgeable `sub` goes, and the `McpTotal` comment is reduced to what is still true (a ceiling for all requests).
4. Compose: `mcp` gets `Mcp__Authority` and starts after `idp`. `.env.example` and `scripts/init-env.*` need nothing new.
5. Docs: 8.3 (the MCP row: the token is validated at the MCP server and still forwarded), 8.4.7, 5.7 (`McpRequestGuard` row, the sentence "The token is not validated here"), 7.2 (`Mcp__Authority`), the threat model rows that mention a forged `sub` or an unvalidated token.

### Stage 2: audiences, scopes and exchange
6. **IdP** (domain-agnostic: audiences, scopes and permissions are configuration, not domain rules):
   - `AllowTokenExchangeFlow`; scopes `mcp:read` and an audience `clippyjobs-mcp` next to `clippyjobs-api`; the `password` grant accepts a resource (audience) so a token for the MCP server can be requested directly (demo, tests, other clients).
   - Client permissions: only the `api` and `mcp` clients may exchange; each may request only the audiences and scopes configured for it (`api` → `clippyjobs-mcp` with `mcp:read`; `mcp` → `clippyjobs-api` with `api:read`); an exchanged token has at most the roles of the subject token and the scopes of the rule, never outlives the subject token, adds `act`, and only subject tokens of the expected audience are accepted per client (`api` → `aud=clippyjobs-api`, `mcp` → `aud=clippyjobs-mcp`; a subject token with the wrong `act` is refused, see "As built in 2a"), and has the configured lifetime (`mcp` token 10 minutes, `api` token 2 minutes, both settings with validation).
   - **As built in 2a:** an exchange rule per client (`Idp__Clients__<n>__Exchange__<m>__*`: `SubjectAudience`, `SubjectActor`, `Audience`, `Scopes`, `LifetimeMinutes`) replaces the generic wording above, and a subject token is accepted only from the actor the rule names instead of "never one with `act`" (the narrow MCP token carries `act`). The `password` grant with a resource came in 2c, because `resource` must be an absolute URI: the IdP maps configured resource URIs to an audience, scopes and lifetime (`Idp__Token__Resources__<n>__*`, arc42 [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider)), and the `mcp` client has a second exchange rule for such direct tokens (no `SubjectActor`).
   - **Done in 2d** (`TokenExchange` limit, [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)): the token endpoint's rate limit (`Token`, per client IP, 10 burst, 1 per 30 s) would be shared by every assistant exchange of the `api` container and by every uncached one of the `mcp` container; size it for that (a separate, higher limit for the exchange clients, or the settings in [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) and test it.
   - New confidential clients `clippyjobs-api` and `clippyjobs-mcp` in the provisioning (`IdpOptions` and the seed, like the agent client), secrets from `.env` (`API_IDP_CLIENT_SECRET`, `MCP_IDP_CLIENT_SECRET`, at least 32 characters, generated by `scripts/init-env.*`, listed in 7.2).
7. **API**:
   - The assistant endpoint exchanges the validated recruiter token for a `clippyjobs-mcp` token and sends that to the agent in `X-Recruiter-Token` (the header keeps its name; it now carries the narrow token). An IdP failure is a `502`-style error with its own code in the error tables; the token is never logged.
   - An authorisation requirement for tokens with an `act` claim: `GET` and `HEAD` only, `403` with the existing forbidden code otherwise. It applies to every policy of the recruiter endpoints.
   - The audit and log context records `act` (the delegating client) next to the recruiter.
   - **As built in 2b:** the rule and the log property are described in arc42 [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation) and [8.6](../../arc42/08-crosscutting-concepts.md#86-logging-and-observability); `act` is not added to the audit trail because a delegated token cannot write ([8.11](../../arc42/08-crosscutting-concepts.md#811-auditing)).
8. **MCP server**:
   - The audience is now `clippyjobs-mcp` and the scope `mcp:read`; the panel token (`aud=clippyjobs-api`) is refused with `401`.
   - An `IApiTokenExchange` port in Domain (`Task<string> ForApiAsync(string subjectToken)`), implemented in Infrastructure with a typed `HttpClient` to the IdP token endpoint (client credentials of the `mcp` client, RFC 8693 parameters), the resilience settings of the API client and an in-memory cache per subject token (`jti`) until 30 seconds before the exchanged token expires, bounded in size.
   - `ClippyJobsApiClient` sends the exchanged token. The recruiter's token and the exchanged one are never logged or returned; the hygiene tests cover both.
   - **As built in 2d:** the RFC 8693 client is shared by the API and the MCP server (`TokenExchangeClient` in `ClippyJobs.Common`), the cache key is a hash of the subject token instead of its `jti`, and `ForApiAsync` also takes a cancellation token (arc42 [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp)).
9. **Agent**: no change in its code (it forwards the header it gets); its tests and the arc42 text say the header carries a narrow token.
10. Compose and configuration: `api` and `mcp` get their client id and secret; startup validation fails for a missing or short secret like the service keys.
11. Docs: 5.4 (IdP: grants, scopes, audiences, exchange), 5.7 (also the container table and diagram), 5.2.12 and 5.3 (what the API and the agent forward), [3](../../arc42/03-context-and-scope.md) (diagram labels and the interface table rows for MCP and the assistant), [6.7 and 6.8](../../arc42/06-runtime-view.md) (the sequence diagrams that show "Bearer forwarded"), [10](../../arc42/10-quality-requirements.md) (QS-14), 7.2 (new variables) and 7.1 (`mcp` reaches `idp`), 8.4.4 (the `McpTools` row: the key is no longer chosen by the caller), 11 (risk D11, no revocation, still true after stage 2), 8.3 (token table, the three MCP rows), 8.4.7, 8.4.8, 8.5 (new rows: delegated token used for a write, exchange abuse, stolen narrow token), the glossary (*delegated token*, *token exchange*, and the entries *MCP server* and *AI assistant*, which say "with the recruiter's token") and `docs/analysis/README.md`. [ADR-017](../../arc42/adr/ADR-017-read-only-mcp-server.md) and [ADR-018](../../arc42/adr/ADR-018-ai-assistant-read-only-advisor.md) get a "see also ADR-019" line where they describe forwarding; ADR-019 becomes **Accepted** with the spike result and the assumptions marked as checked.

## Acceptance Criteria
- [x] The spike result is in ADR-019 and every assumption A1 to A6 is marked as checked or the decision is changed accordingly.
- [x] Stage 1: an invalid, expired, foreign-issuer or role-less token gets `401` before any rate-limit slot is used and before any API call; the rate-limit key is the verified `sub`; forged `sub` values cannot choose a bucket.
- [x] Stage 2: the agent and the CLI only ever hold a `clippyjobs-mcp` token with `mcp:read`; it is refused by every API endpoint (wrong audience), and a panel token is refused by the MCP server.
- [x] A token exchanged for the API is accepted on `GET` and `HEAD` and refused on every other method, on every endpoint that requires authorisation, with the existing forbidden code; a direct recruiter token still works as before. *Tested with signed test tokens on every endpoint (2b) and with a real exchanged token against the compose stack (2d).*
- [x] The exchange never widens roles or scopes, never outlives its configured lifetime or its subject token, and is only possible for the configured clients and audiences. A subject token of the wrong audience, or one whose `act` is not the actor the rule names, is refused, so a narrow token cannot be renewed by exchanging it again.
- [x] The cache returns the same token for repeated calls, asks the IdP again after the lifetime, is bounded, and survives an IdP error without caching it.
- [x] A recruiter sees the same data through the assistant as before; `tool-contract.json` is unchanged and the existing integration and contract suites pass.
- [x] No token (recruiter, `mcp`, exchanged) and no client secret appears in a log line, an error, a tool result or a prompt (hygiene tests extended).
- [ ] `docker compose up --build` starts every service healthy and the assistant answers a question that needs a tool call. *Checked without a model key (2d): the backend services start, tool calls with real exchanged tokens return data, and an assistant question reaches the MCP server through the CLI. An answer of the real model needs `ANTHROPIC_API_KEY` and is still to be checked.*
- [x] arc42 and `docs/analysis` match the code, and `grep -rniE "not validated|unchanged|forwards? (it|the recruiter|exactly)|forged .sub|forwarded token" docs` finds no stale statement.

## Tests
- Spike: the OpenIddict token exchange behaviours of the three questions above (kept as tests when they are worth keeping).
- Stage 1, `McpServer.Tests` (the integration suite with the test token helper signed by a test key and a test authority): valid, expired, wrong issuer, wrong signature, `alg=none`, missing role, missing token (all `401`), rate-limit key per verified `sub`, a forged `sub` with a bad signature lands in `unidentified`, the existing hygiene and rate-limit tests with signed tokens.
- IdP (`IdentityProvider.Tests`): exchange allowed and refused per client, audience and scope limits, roles never widened, `act` or the delegation scope present, lifetimes, an expired or foreign subject token, `client_credentials` and `password` unchanged.
- API (`Api.IntegrationTests`): delegated token on a `GET` (ok) and on every write endpoint (`403`), wrong audience (`401`), the assistant endpoint exchanges and forwards the narrow token, an IdP failure gives the documented error, `act` in the log context.
- MCP Infrastructure (`McpServer.Infrastructure.Tests`): the exchange client (request parameters, errors, no token in logs) and the cache (hit, expiry, bounded size, concurrent first calls make one exchange).
- Architecture: the exchange port is in Domain, its implementation and the cache in Infrastructure, no new package in Domain or Application.
- Existing suites unchanged: the whole solution, `Dockerfile.mcp` and CI build, and the agent's tests.
