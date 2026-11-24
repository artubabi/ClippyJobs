# ADR-009: Serilog – Console and Daily File with 30-day Retention

**Status:** Accepted

## Context
Logs are needed for diagnostics (console for `docker logs`) and as a durable record on disk. Logs must not become a channel for leaking candidate data or prompts.

## Decision
- All .NET hosts use Serilog with a console sink and a file sink (`rollingInterval: Day`, `retainedFileCountLimit: 30`), configured in `appsettings.json`.
- Logs are structured and carry a `CorrelationId`. CV content, prompts, model responses, candidate e-mail addresses and secrets are forbidden in logs.
- The agent service (Python) writes JSON logs to stdout with the same `CorrelationId`.

## Consequences
- (+) Consistent diagnostics across the whole flow, automatic retention.
- (−) The ban on logging content makes debugging model behaviour harder. Stored assessments and rationales in the database serve that purpose instead.
