# 4. Solution Strategy

## 4.1 Key Decisions

| Area | Decision | ADR |
|------|----------|-----|
| Backend structure | Modular .NET monolith with a layered Core (`Domain` → `Application` → `Infrastructure`), non-core functionality in separate projects | [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) |
| Agent | Separate Python service built on the Claude Agent SDK with custom tools (in-process MCP) | [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) |
| Agent integration | Asynchronous runs commissioned by the API. Agent tools are narrow, run-scoped API endpoints for the `Agent` role. | [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) |
| Persistence | EF Core for entity mapping, DbUp (console) for schema migrations only | [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) |
| Identity | Simplified custom IdP issuing RS256 JWTs, verified by the API via JWKS and policies | [ADR-005](adr/ADR-005-own-idp-jwt-rs256-jwks.md) |
| Untrusted CVs | Defence in depth against prompt injection: safe PDF extraction, sanitisation, data isolation, output validation, flags | [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) |
| Human control | The agent only recommends. Rejection is domain behaviour available to the recruiter only. | [ADR-007](adr/ADR-007-human-decides-rejection.md) |
| Fairness audit | Deterministic counterfactual pairs from templates, McNemar and Wilcoxon tests with Holm correction | [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) |
| Logging | Serilog: console and daily file, 30-day retention, no CV content or prompts | [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) |
| PDF CVs and synthetic data | Text extraction from PDF with hidden-content detection. The `ClippyJobs.SyntheticData` library renders CVs to PDF for the seed and the audit. | [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) |
| Candidate applications | Public careers portal in the same SPA, anonymous applications (PDF + e-mail), per-IP rate limiting, no automatic screening | [ADR-011](adr/ADR-011-anonymous-candidate-submissions.md) |

## 4.2 Quality Goals and Approaches

| Quality goal | Approach |
|--------------|----------|
| Agent security | Only visible text is extracted from the PDF, and hidden content is flagged. CVs are sanitised in Core before the agent can read them. The agent sees a CV only as data inside a dedicated block. Built-in SDK tools (Bash, files, web) are disabled. Custom tools are read-only or proposal-only and scoped to a single run. Results are validated by the API. The model API key exists only in the agent container. |
| Fairness and accountability | Per-requirement assessment with quotes from the CV. Audit trail for every action. `ClippyJobs.FairnessAudit` module with a counterfactual test and noise control (A/A pairs). |
| Human control | Rules in the `Application` entity: moving to `Rejected` requires a recruiter actor and a reason. No agent tool can change a pipeline stage. `Recruiter` policy on decision endpoints. |
| Cost control | Anonymous applications never start the agent. Screening is commissioned only by the recruiter for a chosen number of CVs. `max_turns` and `max_budget_usd` in every SDK run. Daily budget enforced by the API. Run timeout enforced by scheduling. |
| Maintainability and testability | Rich entities unit-tested without infrastructure. Replaceable ports in Domain (fake agent in tests). Small application services. |

## 4.3 Technology Approach

- **Backend:** ASP.NET Core 10 minimal APIs, EF Core (SQL Server provider), DbUp, Serilog.
- **Frontend:** Angular (standalone components): public routes (`/careers`) and a recruiter panel behind an authentication guard. API calls via `HttpClient` with a JWT interceptor.
- **Agent:** Python, `claude-agent-sdk`, **Claude Sonnet** model (configurable), a lightweight HTTP server (FastAPI) accepting run requests.
- **PDF:** text extraction with glyph colour, size and position information (e.g. PdfPig) in `Core.Infrastructure`. PDF generation from templates (e.g. QuestPDF) in `ClippyJobs.SyntheticData`.
- **Audit statistics:** exact McNemar (binomial) and Wilcoxon signed-rank tests implemented in .NET in `ClippyJobs.FairnessAudit`, tested against known examples.
- **Runtime:** `docker compose` (app, API, IdP, agent, scheduling, MS SQL, migrator as a one-off job).
