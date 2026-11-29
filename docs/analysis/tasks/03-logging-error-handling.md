# 03 – Logging and Error Handling

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/logging-error-handling` |
| **Depends on** | 01 |
| **Unlocks** | 04 |
| **arc42** | [8.6](../../arc42/08-crosscutting-concepts.md#86-logging-and-observability), [8.7](../../arc42/08-crosscutting-concepts.md#87-error-handling), [ADR-009](../../arc42/adr/ADR-009-serilog-console-and-daily-file.md), [ADR-012](../../arc42/adr/ADR-012-error-handling-friendly-exception-codes.md) |

## Goal
Shared logging, correlation and error-handling infrastructure, reusable by every .NET host (Api, IdP, DbMigrator, and the FairnessAudit console host until [task 28](28-fairness-audits-in-web-app.md)).

## Scope
- In: Serilog configuration, correlation id, `FriendlyException`, `ErrorHandlingMiddleware`.
- Out: rate limiting (task 10), authentication (task 06), frontend translations (task 05).

## Recipe

### API
1. In `Core.Domain`, add `FriendlyException` with `string Code`, `int StatusCode` (default 422) and optional field errors (`IReadOnlyDictionary<string, string[]>` of codes). Add small subclasses for common statuses, e.g. `ConflictException` (409) and `NotFoundException` (404). Unit-test that the code and status are preserved.
2. Add an `AddClippyJobsSerilog(this IHostApplicationBuilder)` extension in a small shared hosting library `src/ClippyJobs.Common` (arc42 5.1, referenced by every host, including the IdP, which must not reference Core):
   - read configuration from the `Serilog` section,
   - console sink and file sink `logs/<application-name>-.log`, `rollingInterval: Day`, `retainedFileCountLimit: 30` (declared in the host's `appsettings.json`, including an output template that prints `CorrelationId`),
   - enrichers: `FromLogContext`, application name, machine name,
   - a comment linking to the "forbidden in logs" rule in arc42 8.6.
3. Add `appsettings.json` `Serilog` sections for `ClippyJobs.Api` (minimum level Information, Microsoft.AspNetCore at Warning).
4. Correlation id middleware (in the shared hosting library): read `X-Correlation-Id` or generate one, push it to `LogContext`, return it in the response header. Provide an `ICorrelationIdAccessor` for outgoing HTTP calls and auditing.
5. `app.UseSerilogRequestLogging()`.
6. `ErrorHandlingMiddleware` (shared hosting library), registered after the correlation id and request logging middleware (so every error body and log line carries the correlation id). The library cannot reference Core, so each host registers its exception mappings (`ErrorMappingOptions.Map<T>`), and the API maps `FriendlyException`. It implements the mapping table in arc42 8.7:
   - `FriendlyException` → its status, ProblemDetails with `code`, `correlationId` and `errors`,
   - `BadHttpRequestException` / validation → 400 `validation_failed`,
   - any other exception → 500 `unexpected_error`, logged at `Error`, no exception message or stack trace in the body (also in Development; the details are in the log).
   - Also map the `401`/`403`/`429` status codes to ProblemDetails with their codes (`UseStatusCodePages` or the authorisation/rate limiter `OnRejected` hooks).
7. Add a `logs/` volume to the `api` service in `docker-compose.yml` (the Dockerfile creates `/app/logs` writable for the non-root user). `logs/` is already in `ClippyJobsApi/.gitignore`.

## Acceptance Criteria
- [x] Every API response contains `X-Correlation-Id`, and log lines for the request carry the same value.
- [x] A test endpoint (integration test only) throwing each exception type returns the expected status and a ProblemDetails body with `code` and `correlationId`.
- [x] An unhandled exception returns 500 with code `unexpected_error` and without the exception message.
- [x] A log file `logs/ClippyJobs.Api-<date>.log` is created when the API runs.

## Tests
- Unit tests for `FriendlyException`.
- Integration tests for the exception-to-status mapping and the correlation header.
