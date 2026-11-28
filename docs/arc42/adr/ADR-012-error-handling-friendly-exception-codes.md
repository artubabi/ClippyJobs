# ADR-012: Error Handling with FriendlyException Codes and en/pl Translations

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Users must see understandable messages in English or Polish, and internal error details must never leak. If the backend produced the message text, it would need to know the user's language, and the messages would be scattered across the code.

## Decision
- Expected errors are thrown as `FriendlyException` (in `Common.Abstractions`) with a stable code and an HTTP status.
- A single `ErrorHandlingMiddleware` in the shared `ClippyJobs.Common` library (used by the API and the IdP) converts every exception into a ProblemDetails body with `code` and `correlationId`. Unhandled exceptions become `500` with code `unexpected_error` and no details.
- The SPA translates the code with Transloco dictionaries (`en.json`, `pl.json`, key `errors.<code>`). Unknown codes fall back to "Something went wrong" / "Coś poszło nie tak".
- The mapping table is in [8.7](../08-crosscutting-concepts.md#87-error-handling).

## Consequences
- (+) The backend is language-independent, and all user texts are in one place.
- (+) No exception message or stack trace reaches the client.
- (−) Every new code needs a translation in both dictionaries. A frontend test checks that all known codes have both translations.
