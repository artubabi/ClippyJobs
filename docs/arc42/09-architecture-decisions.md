# 9. Architecture Decisions

[← Back to contents](README.md)

Key decisions are recorded as short ADRs (Status / Context / Decision / Consequences) in the [adr/](adr/) directory. An ADR states the decision and its rationale and links to the arc42 section that describes the details. A new decision is a new file with the next number. Once the system is implemented, a changed decision becomes a new ADR, and the old one gets the status "Superseded by ADR-xxx".

| ADR | Title | Status |
|-----|-------|--------|
| [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) | Modular Core with Domain / Application / Infrastructure layers | Accepted |
| [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) | Agent as a separate Python service on the Claude Agent SDK | Accepted |
| [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) | API ↔ agent communication and tool permissions | Accepted |
| [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) | EF Core for mapping, DbUp for schema migrations | Accepted |
| [ADR-005](adr/ADR-005-openiddict-idp-jwt-roles.md) | Domain-agnostic OpenIddict IdP issuing JWTs with role claims | Accepted |
| [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) | CV as untrusted input – defence in depth against prompt injection | Accepted |
| [ADR-007](adr/ADR-007-human-decides-rejection.md) | Rejection is always the recruiter's decision | Accepted |
| [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) | Fairness audit – template-based counterfactuals and statistical tests | Accepted |
| [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) | Serilog – console and daily file with 30-day retention | Accepted |
| [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) | PDF CVs and the synthetic data library | Accepted |
| [ADR-011](adr/ADR-011-anonymous-applications-with-predefined-cvs.md) | Anonymous applications with predefined, seeded CVs | Accepted |
| [ADR-012](adr/ADR-012-error-handling-friendly-exception-codes.md) | Error handling with `FriendlyException` codes and en/pl translations | Accepted |
| [ADR-013](adr/ADR-013-audit-trail-ef-core-interceptor.md) | Audit trail through an EF Core `SaveChanges` interceptor | Accepted |
| [ADR-014](adr/ADR-014-common-libraries-abstractions-and-implementation.md) | Shared libraries in the abstractions + implementation style | Accepted |
| [ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md) | One active application per CV and posting | Accepted |
| [ADR-016](adr/ADR-016-fairness-audit-runs-in-the-api.md) | The fairness audit runs in the API process | Accepted |
| [ADR-017](adr/ADR-017-read-only-mcp-server.md) | A separate, read-only MCP server in .NET with the recruiter's token | Accepted |
| [ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md) | The AI assistant is a read-only advisor in the agent service | Accepted |
| [ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md) | The MCP server validates audience-bound tokens and exchanges them for the API | Accepted |
| [ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md) | Demo users in Microsoft Identity, created by the migrator | Accepted |
| [ADR-021](adr/ADR-021-separate-auditor-role.md) | Separate auditor role for the fairness audit | Accepted |
| [ADR-022](adr/ADR-022-https-only-with-local-ca.md) | HTTPS only with a local certificate authority | Accepted |
| [ADR-023](adr/ADR-023-authorization-code-flow-with-pkce.md) | Authorization code flow with PKCE for users | Accepted |
