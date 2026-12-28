# ADR-019: The MCP Server Validates Audience-bound Tokens and Exchanges Them for the API

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. Both stages are implemented ([task 33](../../analysis/tasks/33-mcp-token-validation-and-exchange.md)). The context below describes the system before this decision. Since [ADR-023](ADR-023-authorization-code-flow-with-pkce.md) the IdP has an authorization endpoint, the `password` grant is gone, and a user can no longer ask directly for a token for the MCP server: what is said about that below (the `resource` parameter, the second exchange rule) is history.

## Context
[ADR-017](ADR-017-read-only-mcp-server.md) forwards the recruiter's token unchanged to the API and a shared service key identifies the MCP client ([8.3](../08-crosscutting-concepts.md#83-authentication-and-authorisation)). That is simple and the API stays the only place that decides what a recruiter may read. Looking at it for a production setting, it has five weaknesses:

1. **The token is not validated by the MCP server.** A forged or expired token is only rejected after it has used a slot of the rate limit and an API call. `RecruiterPartition` takes `sub` from an unverified token, so a holder of the service key can pick or spread over any number of buckets. The `McpTotal` ceiling exists only to limit that.
2. **The token is a full API token.** It has `aud=clippyjobs-api` and the `Recruiter` role, so it also works on the decision endpoints (reject, shortlist). In the assistant flow it travels from the SPA through the API and the agent into the environment of the Claude Code CLI, and it is valid for up to 60 minutes. A leak anywhere on that path allows writes, although the MCP server itself has no write path.
3. **Token passthrough.** The MCP authorisation specification forbids a server from passing on a token that was not issued for it, because a token for one audience then works for another.
4. **No scope and no delegation marker.** The API cannot tell a recruiter's own request from one made through the MCP server or the assistant, so it cannot refuse writes for the second kind and the audit trail cannot show it.
5. **One static service key for every client.** It cannot be rotated or revoked per client and says nothing about who is calling.

The identity provider ([5.4](../05-building-block-view.md#54-level-2--clippyjobsidentityprovider)) is domain-agnostic: it knows users, clients and roles, and issues RS256 JWTs through `POST /connect/token` with the `password` and `client_credentials` grants. It has no scopes, no per-client audience and no authorization endpoint today. Token storage is disabled, so a token cannot be revoked; only its lifetime ends it.

## Decision
Keep forwarding the **recruiter's identity** (the person stays in the logs and the audit trail, the API still decides), but stop forwarding the **recruiter's API token**. Two token exchanges (OAuth 2.0 Token Exchange, RFC 8693) give every hop a token for exactly that hop, in two independent stages:

- **Stage 1: the MCP server validates the token it receives.** `AddJwtBearer` against the IdP like the API (issuer, signature, lifetime, role). Garbage and forged tokens get `401` before any rate-limit slot or API call, and the rate-limit bucket is keyed on the verified `sub`. The token is still forwarded unchanged. Needs no change in the IdP or the API.
- **Stage 2: audience, scope and exchange.**
  - The IdP issues tokens with an audience and a scope per use: `aud=clippyjobs-mcp` with `mcp:read` for the MCP server, and still `aud=clippyjobs-api` for the API. The names come from configuration, so the IdP stays domain-agnostic.
  - The IdP enables the token exchange grant. Only clients that have the permission may use it, each may ask only for the audiences and scopes configured for it, and the new token never has more roles than the subject token (its scopes are those of the rule, because scopes belong to their audience), is shorter-lived and never outlives it (`exp` at most that of the subject token). The IdP also restricts the subject token per client: the `api` client may exchange only tokens with `aud=clippyjobs-api`, the `mcp` client only tokens with `aud=clippyjobs-mcp`, and each rule names the actor the subject token must have been delegated by (see A1), so a leaked narrow token cannot be renewed by the client that made it. The exchanged token keeps `sub` and the roles and adds an `act` claim with the client that exchanged it. With a single hop per token `act` is flat (`act.sub` = the client); the API's read-only rule and the request log use its presence and `act.sub`.
  - **The API exchanges for the MCP audience.** After the `Recruiter` policy has validated the recruiter's token in the assistant endpoint, the API exchanges it for a `clippyjobs-mcp` token (short-lived, `mcp:read`) and passes that to the agent. The agent and the CLI never hold a token that works on the API.
  - **The MCP server exchanges for the API audience.** It accepts only `aud=clippyjobs-mcp` tokens with `mcp:read`, exchanges the token for a very short-lived `clippyjobs-api` token with the `act` claim, and calls the API with that. The result is cached in memory per subject token until shortly before it expires, so a tool call does not cost an IdP round trip each time.
  - **The API refuses writes for delegated tokens.** A token with an `act` claim is accepted on `GET` and `HEAD` only (an authorisation requirement next to the `Recruiter` policy). This is a third barrier after the MCP server's `GET`-only client and its read-only tools.
- **The service key stays** for internal clients in both stages. Per-client credentials or mutual TLS for the agent, and OAuth discovery for external clients, are separate decisions (below).

```mermaid
sequenceDiagram
    participant SPA
    participant API as API
    participant IdP
    participant Agent as Agent + CLI
    participant MCP as MCP server

    SPA->>API: POST /api/assistant/chat (recruiter token, aud=api)
    API->>IdP: token exchange (subject = recruiter token, audience = mcp)
    IdP-->>API: token aud=mcp, scope mcp:read, act=api, short-lived
    API->>Agent: POST /assistant (that token, service key)
    Agent->>MCP: tool call (token aud=mcp, service key)
    MCP->>MCP: validate token (issuer, signature, exp, aud, scope)
    MCP->>IdP: token exchange (subject = mcp token, audience = api), cached
    IdP-->>MCP: token aud=api, act=mcp, 1 to 2 minutes
    MCP->>API: GET (token aud=api, act=mcp)
    API->>API: Recruiter policy, GET only for tokens with act
```

### Rejected options
- **Keep forwarding as it is.** Cheapest, but leaves weaknesses 1 to 4. Stage 1 alone removes weakness 1 at almost no cost, so staying here is no longer worth it.
- **A service account with the client credentials grant.** Already rejected in ADR-017 and rejected again: the API would see only the service, so the audit trail and logs lose the person, and the per-recruiter rules would have to be rebuilt in the MCP server. A bug or a prompt-injected tool call then runs with the service's rights instead of the recruiter's (confused deputy). It also needs the same IdP work (a client, a role, a policy) as token exchange, without the benefit.
- **The MCP server issues its own tokens.** It would become a second authorisation server with its own keys and lifecycle, for no gain over the IdP.
- **Only an audience for the MCP server, with the MCP server passing that token on to the API.** That is the passthrough the specification forbids; the API would have to accept the MCP audience and the separation would be lost.

## Assumptions
These come from the analysis and were checked during the implementation.
- **A1. Checked (task 33, stage 2a, OpenIddict 7.9.0: by hand against the running compose IdP, and by integration tests in CI).** Token exchange works with token storage disabled and the ephemeral encryption key:
  - OpenIddict validates the `subject_token` itself before our endpoint runs: a signed, non-encrypted access token of this IdP is accepted (a garbage or tampered one is `invalid_grant`, an expired one fails the same lifetime check). Our code gets the validated principal from `AuthenticateAsync`.
  - The new token carries what the principal factory sets: `act` is a JSON claim `{"sub": "<client>"}` (the `JsonClaimValueTypes.Json` claim is written as a JSON object), scope, audience and a per-request lifetime. Roles are copied from the subject token only. `exp` is capped at the subject's by our `TokenExchangeService`, because OpenIddict does not do it.
  - The `audience` parameter exists for token exchange only, must be registered (`server.Audiences`, like scopes) and needs the client's audience permission (`aud:` permission); scopes the same (`scp:`), the grant needs `gt:urn:ietf:params:oauth:grant-type:token-exchange`. So the per-client limits of the decision come from OpenIddict's own permissions, generated from the configured rules.
  - The subject token's audience must be the id of the client that exchanges it (found when the CI integration tests failed with unrelated names; the compose clients `clippyjobs-api` and `clippyjobs-mcp` are named like the audiences of the tokens they take, so the real configuration satisfies it). Audience names and client ids of exchanging clients are therefore the same strings.
  - The `resource` parameter (the only way to name an audience in the `password` grant) must be an absolute URI, so audience names like `clippyjobs-mcp` cannot be passed in it. The IdP therefore maps configured resource URIs to an audience, scopes and lifetime (`Idp:Token:Resources`, [5.4](../05-building-block-view.md#54-level-2--clippyjobsidentityprovider)); compose maps the MCP server's URI to `clippyjobs-mcp` ([7.2](../07-deployment-view.md#72-configuration-and-secrets)), so a user can ask for a token the MCP server accepts after stage 2 (task 33, stage 2c). Checked against OpenIddict 7.9.0 in the compose IdP.
  - **The decision is refined where the spike showed it cannot work as written:** "a token that already carries `act` is refused as a subject" would also refuse the `clippyjobs-mcp` token that the API's exchange made and that the MCP server must exchange. Instead every exchange rule names the *actor* the subject token must have (`SubjectActor`; none means a direct token). The `api` client takes direct recruiter tokens only, the `mcp` client takes only `clippyjobs-mcp` tokens, either delegated by `clippyjobs-api` or asked for directly by a user with the MCP resource (a second rule without `SubjectActor`). A client cannot exchange what it made, a token never outlives its subject, so a chain cannot extend a lifetime, and `act` stays flat (the client of the last hop; the first hop is visible in the API's request log of the assistant call, under the same correlation id).
- **A2. Checked.** An extra IdP call on the first tool call of each token is acceptable. The cache covers the rest until 30 s before the exchanged token expires. The IdP's token endpoint needed a separate rate limit for token exchange, because each service exchanges for all recruiters from one address ([8.4.4](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)).
- **A3. Checked (compose).** The MCP server can reach the IdP (discovery and JWKS in stage 1, the token endpoint in stage 2) on the compose networks.
- **A4. Still true.** The assistant flow is the only client that matters for stages 1 and 2: it always has a recruiter. Unattended clients (no recruiter) are not served and would need an explicit second mode (a service client with a narrow read-only role), which is not part of this decision.
- **A5. Checked.** Token lifetimes: the `mcp` token must outlive one assistant answer, which ends after at most 115 s ([time-out chain](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), so 10 minutes are enough (less when the recruiter's own token ends earlier: the tools then answer `auth.unauthenticated`); the exchanged `api` token 2 minutes. Both configurable, and an end of life is the only revocation, as today.
- **A6. Checked.** The MCP server stays stateless (the token cache is an optimisation that may be lost at any time) and read-only, and the service key stays on the `backend` network only ([8.4.7](../08-crosscutting-concepts.md#847-mcp-server)).

## Later, as separate decisions
- **OAuth discovery for external MCP clients** (for example a desktop AI client outside the compose network): the MCP server as an OAuth resource server with protected resource metadata (RFC 9728) and a `WWW-Authenticate` challenge, audience binding through resource indicators (RFC 8707), and an authorization endpoint with PKCE and a sign-in page in the IdP, which does not exist yet. The MCP authorisation specification is still moving (client registration in particular), so it is checked again when this is taken up. 8.4.7 says today that this is not part of the design.
- **Per-client identity for internal clients:** replace the shared service key of the agent by its own client credentials or mutual TLS, with rotation.

## Consequences
- (+) A token that leaks from the agent, the CLI or the MCP server is worth much less: it is read-only, audience-bound and short-lived, and the API refuses writes for it.
- (+) The API still acts for the recruiter (`sub` and the roles are kept), and its request log now also shows the delegating client. The audit trail needs no field for it, because a delegated token cannot write ([8.11](../08-crosscutting-concepts.md#811-auditing)).
- (+) Forged tokens cost nothing but a `401`, and the rate-limit key can no longer be chosen by the caller.
- (+) Stage 1 is useful on its own and can be merged first. Its audience check (`clippyjobs-api`, the panel token) is temporary: stage 2 changes it to `clippyjobs-mcp`.
- (−) The IdP gets a new grant, scopes, audiences and client permissions, so it is no longer only a password and client-credentials server. It stays domain-agnostic.
- (−) The API and the MCP server become IdP clients with their own secrets ([7.2](../07-deployment-view.md#72-configuration-and-secrets)).
- (−) More moving parts per tool call (cache, exchange, expiry), and more time-based failure modes to test.
- (−) Without token storage there is still no revocation, so a stolen token works until it expires.
- (−) Clients that send the recruiter's panel token to the MCP server directly stop working after stage 2; they need a token with the MCP audience (for example `POST /connect/token` with the `password` grant and the MCP resource).
