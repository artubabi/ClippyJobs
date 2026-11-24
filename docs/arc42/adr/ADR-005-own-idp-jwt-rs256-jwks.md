# ADR-005: Simplified Custom IdP, RS256 JWT and JWKS

**Status:** Accepted

## Context
The application has a single user account, the recruiter (login and password are GUIDs stored in secrets). Candidates have no accounts. The agent needs a service identity. A separate IdP project validates credentials and issues tokens, and the API validates tokens through policies assigned to endpoints.

## Decision
- `ClippyJobs.IdentityProvider` keeps in its secrets the recruiter login with the PBKDF2 hash of the password, and the agent's client id with the hash of its client secret.
- `POST /connect/token` supports `password` (role `Recruiter`) and `client_credentials` (role `Agent`). Tokens are RS256-signed JWTs.
- The IdP publishes its public key at `/.well-known/jwks.json`. The API verifies tokens with `AddJwtBearer` and never holds the private key.
- API endpoints declare `RequireAuthorization("Recruiter" | "Agent")` explicitly. Only the careers portal endpoints are anonymous (ADR-011).

## Consequences
- (+) The API cannot issue tokens. Key rotation is possible via `kid`.
- (+) Separate human and agent roles support human-in-the-loop.
- (−) The custom IdP is not production-grade (no MFA, refresh tokens or user management). This is a deliberate simplification.
