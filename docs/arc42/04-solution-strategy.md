# 4. Solution Strategy

[← Back to contents](README.md)

## 4.1 Key Decisions

The full list is in the [ADR index](09-architecture-decisions.md). Summary:

| Area | Decision | ADR |
|------|----------|-----|
| Backend structure | Modular .NET monolith with a layered Core, non-core functionality in separate projects | [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) |
| Agent | Separate Python service on the Claude Agent SDK with custom tools | [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) |
| Agent integration | Asynchronous runs commissioned by the API, narrow run-scoped tool endpoints | [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) |
| Persistence | EF Core for mapping, DbUp for schema migrations | [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) |
| Identity | Domain-agnostic OpenIddict IdP issuing JWTs with role claims | [ADR-005](adr/ADR-005-openiddict-idp-jwt-roles.md) |
| Untrusted CVs | Defence in depth against prompt injection | [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) |
| Human control | The agent only recommends, rejection is a recruiter-only domain behaviour | [ADR-007](adr/ADR-007-human-decides-rejection.md) |
| Fairness audit | Template-based counterfactual pairs and statistical tests, started by the auditor and run in the API with a budget per audit | [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md), [ADR-016](adr/ADR-016-fairness-audit-runs-in-the-api.md), [ADR-021](adr/ADR-021-separate-auditor-role.md) |
| Logging | Serilog to the console and a daily file | [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) |
| PDF CVs and synthetic data | Synthetic PDF CVs with hidden-content detection | [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) |
| Candidate applications | Anonymous applications with predefined, seeded CVs only | [ADR-011](adr/ADR-011-anonymous-applications-with-predefined-cvs.md) |
| Error handling | `FriendlyException` codes, `ErrorHandlingMiddleware`, en/pl translations in the SPA | [ADR-012](adr/ADR-012-error-handling-friendly-exception-codes.md) |
| Audit trail | EF Core `SaveChanges` interceptor | [ADR-013](adr/ADR-013-audit-trail-ef-core-interceptor.md) |

## 4.2 Quality Goals and Approaches

| Quality goal ([1.2](01-introduction-and-goals.md#12-quality-goals)) | Approach | Details |
|--------------|----------|---------|
| Agent security | Defence in depth on CVs, least privilege, isolated agent | [8.4](08-crosscutting-concepts.md#84-agent-security) |
| Fairness and accountability | Per-requirement assessment with CV quotes, automatic audit trail, counterfactual audit | [8.8](08-crosscutting-concepts.md#88-fairness-audit-concept), [8.11](08-crosscutting-concepts.md#811-auditing) |
| Human control | Recruiter-only decisions enforced by tools, policies and the domain | [8.4.3](08-crosscutting-concepts.md#843-human-approval) |
| Cost control | Recruiter-commissioned runs, per-run and daily limits, rate limiting | [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) |
| Maintainability and testability | Rich entities, ports in Domain, small services | [8.9](08-crosscutting-concepts.md#89-testability) |

## 4.3 Technology Approach

- **Backend:** ASP.NET Core 10 minimal APIs, EF Core (SQL Server provider), DbUp, Serilog.
- **Identity:** OpenIddict server (Apache-2.0) in a separate host.
- **Frontend:** Angular (standalone components): public routes (`/careers`) and a recruiter panel behind an authentication guard. Runtime translations with Transloco (MIT). API calls via `HttpClient` with JWT and error interceptors.
- **Agent:** Python, `claude-agent-sdk`, **Claude Sonnet** model (configurable), a lightweight HTTP server (FastAPI).
- **PDF:** text extraction with glyph colour, size and position information with PdfPig (Apache-2.0) in `Core.Infrastructure`. PDF generation with PDFsharp/MigraDoc (MIT) in `ClippyJobs.SyntheticData`.
- **Audit statistics:** exact McNemar (binomial) and Wilcoxon signed-rank tests implemented in .NET as pure functions in `Core.Domain` (`FairnessStatistics`, because `FairnessAuditRun.Conclude()` applies them), tested against reference values from SciPy and R.
- **Runtime:** `docker compose` ([7.1](07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment)).
