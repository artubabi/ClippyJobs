# 03 – Logging and Error Handling

| | |
|---|---|
| **Branch** | `feature/logging-error-handling` |
| **Depends on** | 01 |
| **Unlocks** | 04, 06 |
| **arc42** | [8.6](../../arc42/08-crosscutting-concepts.md#86-logging-and-observability), [8.7](../../arc42/08-crosscutting-concepts.md#87-error-handling), [ADR-009](../../arc42/adr/ADR-009-serilog-console-and-daily-file.md) |

## Goal
Shared logging, correlation and error-handling infrastructure, reusable by every .NET host (Api, IdP, DbMigrator, FairnessAudit, Scheduling).

## Scope
- In: Serilog configuration, correlation id, ProblemDetails, global exception handler, `DomainException`.
- Out: request rate limiting (task 10), authentication (task 06).

## Recipe

### API
1. In `Core.Domain`, add `DomainException` (abstract, with `string Code`) and two specialisations used for HTTP mapping: `DomainConflictException` (→ 409) and `DomainValidationException` (→ 422). Unit-test that the code and message are preserved.
2. In `Core.Infrastructure` (or a small `ClippyJobs.Hosting` folder inside it), add a `AddClippyJobsSerilog(this IHostApplicationBuilder)` extension:
   - read configuration from the `Serilog` section,
   - console sink and file sink `logs/<application-name>-.log`, `rollingInterval: Day`, `retainedFileCountLimit: 30`,
   - enrichers: `FromLogContext`, application name, machine name.
3. Add `appsettings.json` `Serilog` sections for `ClippyJobs.Api` (minimum level Information, Microsoft.AspNetCore at Warning).
4. Correlation id middleware in `ClippyJobs.Api`: read `X-Correlation-Id` or generate one, push it to `LogContext`, return it in the response header. Provide an `ICorrelationIdAccessor` for outgoing HTTP calls (used in task 14).
5. `app.UseSerilogRequestLogging()`.
6. `builder.Services.AddProblemDetails()` and an `IExceptionHandler` implementation:
   - `DomainValidationException` → 422, `DomainConflictException` → 409, with `code` and `correlationId` extensions,
   - `BadHttpRequestException` → 400,
   - anything else → 500 with a generic title, logged at `Error`; stack traces only in Development.
7. Add a `logs/` volume to the `api` service in `docker-compose.yml` and `logs/` to `.gitignore`.
8. Document the rule "no CV content, prompts, tokens or e-mails in logs" as a comment in the logging extension.

## Acceptance Criteria
- [ ] Every API response contains `X-Correlation-Id`, and log lines for the request carry the same value.
- [ ] A test endpoint (integration test only) throwing each exception type returns the expected status and a ProblemDetails body with `code` and `correlationId`.
- [ ] A log file `logs/ClippyJobs.Api-<date>.log` is created when the API runs.

## Tests
- Unit tests for the domain exceptions.
- Integration tests for the exception-to-status mapping and the correlation header.
