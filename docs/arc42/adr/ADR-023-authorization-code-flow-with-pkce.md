# ADR-023: Authorization Code Flow with PKCE for Users

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. Replaces the `password` grant of [ADR-005](ADR-005-openiddict-idp-jwt-roles.md) and the direct MCP token of [ADR-019](ADR-019-mcp-validated-audience-bound-tokens.md).

## Context
Users got their token by sending login and password to the token endpoint (`password` grant). OAuth 2.1 removes this grant: any caller could try passwords there, no client was known, and a second tab needed the password again. The system has one user interface with its own styles and two languages, and no third-party clients.

## Decision
- Users get their token only through the authorization code flow with PKCE (`S256`). The IdP supports the `password` grant for nobody.
- The app is a registered public client with fixed redirect addresses. Every token request needs a known client.
- The login form stays the page `/login` of the app. It sends the password to a sign-in endpoint of the IdP, which answers with a session cookie.
- A session lasts 60 minutes from the password and is not extended. Every token ends with the session. There are no refresh tokens.
- "Sign out" ends the session at the IdP too.
- A code works once and for one minute. The IdP therefore stores codes, and only codes: with token storage off, OpenIddict accepts the same code again.
- Nobody can ask directly for a token for the MCP server. Only token exchange makes one.
- Details: [5.4](../05-building-block-view.md#sign-in-endpoints), [6.1](../06-runtime-view.md#61-user-sign-in), [8.3](../08-crosscutting-concepts.md#83-authentication-and-authorisation).

Rejected:
- *A login page in the IdP:* it would keep the password away from the app, but needs a second user interface with its own styles and translations.
- *Refresh tokens:* need storage of all tokens, rotation and more code. Entering the password once an hour is acceptable.
- *An OpenID Connect library in the app:* the discovery document of the IdP names internal addresses, so the library would need manual settings, and the app uses neither ID tokens nor refresh tokens. The remaining code is small.

## Consequences
- (+) The token endpoint accepts no passwords, a stolen code is useless without the verifier, and only registered addresses receive a code.
- (+) A second tab signs in without a password.
- (−) **The app still sees the password**, because the login form is part of it. A script injected into the app could read it. The [Content Security Policy](../08-crosscutting-concepts.md#846-browser-security-headers) is the protection against that.
- (−) One database row per sign-in, deleted at the next start of the IdP.
- (−) The redirect addresses are compared as exact text, so the app can sign in only under the configured addresses (`https://127.0.0.1:8443` does not work).
- (−) The key of the session cookie lives as long as the container: after the IdP is recreated, a new tab asks for the password again. Tokens stay valid.
