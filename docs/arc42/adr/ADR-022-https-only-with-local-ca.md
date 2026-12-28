# ADR-022: HTTPS Only with a Local Certificate Authority

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Until now the system served plain HTTP, to the browser and between the containers. Passwords, tokens and CV data were readable on the network. Browsers also offer some features, such as the cryptography that a sign-in with PKCE needs, only on secure addresses. Nobody signs certificates for `localhost` or for the service names of a compose network, and the system must still start with `docker compose up` alone.

## Decision
- Everything is served over HTTPS: the app, the API and the IdP to the host, and all five services to each other. No container listens on plain HTTP. nginx answers a plain request on its HTTPS port only with a redirect.
- A one-off job creates a local certificate authority (CA) and one certificate per service at the first start and keeps them in Docker volumes. The private key of the CA is deleted right after signing.
- Each service gets only its own key. Every caller checks the certificate of the service it calls; turning the check off is not allowed.
- The user imports the CA once on the computer where the browser runs.
- nginx sends no `Strict-Transport-Security`, because browsers would apply it to every other project on `localhost`.
- Details: [7.1](../07-deployment-view.md#certificates).

Rejected:
- *Certificates in the repository:* their private keys would be public.
- *`mkcert` or `dotnet dev-certs`:* must be installed on every host before the start.
- *One certificate for all services:* every container could pose as every other one.

## Consequences
- (+) Passwords, tokens and CV data are encrypted on every hop.
- (+) Whoever imports the CA trusts exactly these certificates, because nobody can sign another one with it.
- (−) One manual import per computer, and again after about two years or when the volumes were deleted.
- (−) Every caller needs a setting for the CA, and a new service needs a certificate.
- (−) The connections to SQL Server are encrypted, but the certificate of the server is not checked (`TrustServerCertificate=True`).
