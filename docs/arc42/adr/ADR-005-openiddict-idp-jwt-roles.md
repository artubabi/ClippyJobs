# ADR-005: Domain-agnostic OpenIddict IdP Issuing JWTs with Role Claims

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. Superseded for the users by [ADR-020](ADR-020-demo-users-in-microsoft-identity.md): they are no longer provisioned from configuration. Unchanged for the clients. The `password` grant is replaced by the authorization code flow ([ADR-023](ADR-023-authorization-code-flow-with-pkce.md)).

## Context
The recruiter panel needs sign-in, and the agent needs a service identity. Candidates have no accounts. A hand-written token endpoint (hashing, signing, JWKS, discovery) is security-sensitive code that is easy to get wrong. The IdP should not depend on recruitment concepts, so it stays reusable and simple.

## Decision
- `ClippyJobs.IdentityProvider` is a separate ASP.NET Core host in its own container, built on **OpenIddict** (Apache-2.0). It may be layered like Core when it has its own logic ([5.4](../05-building-block-view.md#54-level-2--clippyjobsidentityprovider)).
- The IdP is **domain-agnostic**. It knows only users and clients with role names, provisioned from configuration, and it writes the roles into the token as `role` claims. Only the API maps roles to policies (`Recruiter`, `Agent`).
- Grants: `password` for users and `client_credentials` for clients. Tokens are RS256-signed JWTs without encryption, so the API validates them with `AddJwtBearer` via discovery/JWKS and never holds the private key.
- The IdP stores its data in the shared database in the `idp` schema ([ADR-004](ADR-004-ef-core-mapping-dbup-migrations.md)).
- Details: [8.3](../08-crosscutting-concepts.md#83-authentication-and-authorisation).

## Consequences
- (+) A standard, maintained OAuth 2.0 / OpenID implementation instead of custom token code.
- (+) The IdP can be reused, and new roles need no IdP code changes.
- (+) Separate human and agent roles support human-in-the-loop.
- (−) OpenIddict needs its own tables (scripted for DbUp) and more configuration than a hand-written endpoint.
- (−) The `password` grant is legacy in OAuth 2.1. It is acceptable for this demo with one user and no third-party clients ([11.2 D1](../11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)).
