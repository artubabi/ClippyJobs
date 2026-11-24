# 9. Architecture Decisions

Key decisions are recorded as short ADRs (Status / Context / Decision / Consequences) in the [adr/](adr/) directory. A new decision is a new file with the next number. A changed decision is a new ADR, and the old one gets the status "Superseded by ADR-xxx".

| ADR | Title | Status |
|-----|-------|--------|
| [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) | Modular Core with Domain / Application / Infrastructure layers | Accepted |
| [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) | Agent as a separate Python service on the Claude Agent SDK | Accepted |
| [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) | API ↔ agent communication and tool permissions | Accepted |
| [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) | EF Core for mapping, DbUp for schema migrations | Accepted |
| [ADR-005](adr/ADR-005-own-idp-jwt-rs256-jwks.md) | Simplified custom IdP, RS256 JWT and JWKS | Accepted |
| [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) | CV as untrusted input – defence in depth against prompt injection | Accepted |
| [ADR-007](adr/ADR-007-human-decides-rejection.md) | Rejection is always the recruiter's decision | Accepted |
| [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) | Fairness audit – template-based counterfactuals and statistical tests | Accepted |
| [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) | Serilog – console and daily file with 30-day retention | Accepted |
| [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) | PDF CVs and the synthetic data library | Accepted |
| [ADR-011](adr/ADR-011-anonymous-candidate-submissions.md) | Anonymous candidate applications through a public careers portal | Accepted |
