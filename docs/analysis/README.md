# ClippyJobs – Implementation Analysis

[← Back to repository README](../../README.md)

This folder turns the architecture in [`docs/arc42`](../arc42/README.md) into an ordered list of implementation tasks. Each task is a self-contained recipe that an agent (or a developer) can execute on its own feature branch and deliver as one pull request.

Tasks describe **how** to implement something. The architectural rules they follow (limits, tool list, error codes, conventions…) are defined in arc42, and tasks link to them instead of repeating them.

## Current State (baseline)

| Area | State |
|------|-------|
| API | `ClippyJobsApi/src/ClippyJobs.Api/` (`GET /`, `GET /health`, `GET /me`) with JWT authentication and the `Recruiter`/`Agent` policies (task 06), plus `Core.Domain` (ports, `AuditLogEntry`, `Jobs`), `Core.Application` (`JobPostingService`), `Core.Infrastructure` (DbContext, repositories, audit interceptor), the shared `ClippyJobs.Common` library (Serilog, correlation id, error handling, task 03) and four test projects in `ClippyJobsApi/tests/` (tasks 01 and 04), solution `ClippyJobsApi/ClippyJobsApi.slnx`, Dockerfile, SDK pinned in `global.json` (10.0.404) |
| App | `ClippyJobsApp/`: Angular 22 app (standalone, SCSS, Vitest via `ng test`, Prettier) with the public, recruiter and auditor shells, English/Polish translations (Transloco), HTTP error interceptor and notifications (task 05, see [arc42 5.5](../arc42/05-building-block-view.md#55-level-2--clippyjobsapp)). nginx config proxies `/api/` → `api:8443` with the prefix stripped |
| CI | `.github/workflows/ci.yml`: .NET build and test, Angular lint, format, typecheck, test and build, agent lint, type check and test (task 13), gitleaks (task 02) |
| Infrastructure | `docker-compose.yml` with `certs` (creates the local certificates, task 38), `mssql` (host port 14330, `127.0.0.1` only), `migrator` (DbUp, `Dockerfile.migrator`), `api` (host port 5001, own database login, task 36), `agent` (no host port, task 13), `mcp` (no host port, task 29) and `app` (host port 8443), all over HTTPS (task 38). Variables in `.env.example` (task 04) |
| Database | `ClippyJobs.DbMigrator` with the audit table and the `idp` schema, `ClippyJobsDbContext`, `EfRepository<T>`, audit interceptor, `/health` (task 04). Integration tests run against Testcontainers SQL Server |
| Identity | `ClippyJobs.IdentityProvider.Api`, `.Application`, `.Domain` and `.Infrastructure` (OpenIddict, `idp` schema, client credentials grant, provisioning) and the `idp` compose service. Sign-in, guard and logout in the app (task 06), layering in task 26, the Api reduced to endpoint mapping and command dispatch over `TokenService` and `SigningKeyService`, with the principal factory and the key generator in Infrastructure (task 31, [arc42 5.4](../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider)), the token exchange grant with per-client exchange rules, scopes and audiences and the provisioned clients `clippyjobs-api` and `clippyjobs-mcp` ([arc42 5.4](../arc42/05-building-block-view.md#token-exchange), [ADR-019](../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md)) (task 33 stage 2a) and a separate rate limit for token exchange (stage 2d), users and roles in Microsoft Identity with the demo users created by the migrator ([ADR-020](../arc42/adr/ADR-020-demo-users-in-microsoft-identity.md)) (task 35), the authorization code flow with PKCE and a session cookie instead of the password grant ([ADR-023](../arc42/adr/ADR-023-authorization-code-flow-with-pkce.md)) (task 37) |
| Job postings | `JobPosting` aggregate with requirements, recruiter endpoints under `/job-postings` ([arc42 5.2.4](../arc42/05-building-block-view.md#524-recruiter-api)), list and editor pages in the app (task 07) |
| Synthetic data | `ClippyJobs.SyntheticData`: deterministic CV generator, 21 demo CV PDFs with prompt injection variants, posting templates, seeder with an extension point. `ClippyJobs.DbMigrator` seeds the postings when `SEED_SYNTHETIC_DATA=true` (task 08, [arc42 8.10](../arc42/08-crosscutting-concepts.md#810-synthetic-data)) |
| CV pipeline | `Candidate`, `CvDocument`, `PdfCvTextExtractor`, `RuleBasedCvSanitizer`, `CvRegistrationService`. The migrator registers the 21 demo CVs when seeding (task 09, [arc42 8.4.1](../arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)) |
| Careers portal | Public endpoints ([arc42 5.2.5](../arc42/05-building-block-view.md#525-public-api)), `JobApplication`, per-IP rate limit, careers pages, 27 demo applications (task 10) |
| Candidate pipeline | Pipeline state machine on `JobApplication`, `PipelineService`, recruiter endpoints ([arc42 5.2.6](../arc42/05-building-block-view.md#526-pipeline-api)), kanban board with reject dialog and CV drawer in the app (task 11) |
| Agent tool endpoints | Screening domain model (`ScreeningRun`, `Assessment`, `RequirementEvidence`, `ShortlistProposal`), `AssessmentValidator`, `AgentToolService`, `/agent/runs/{runId}/*` endpoints with the `AgentTools` rate limit ([arc42 5.2.7](../arc42/05-building-block-view.md#527-agent-api), contract in [`contracts/agent-tools.md`](contracts/agent-tools.md)) (task 12) |
| Agent service | `ClippyJobsAgent/`: FastAPI service (`POST /runs`, `GET /health`), token and API clients, the five tools, SDK options without built-in tools, system prompt, `RunExecutor` with completion report, Dockerfile and compose service `agent` ([arc42 5.3](../arc42/05-building-block-view.md#agent-service-implementation)) (task 13) |
| Screening runs | `ScreeningRunService` (start within the daily budget, time out stale runs), `ScreeningRunQueryService`, `HttpAgentClient` with resilience, `ScreeningRunTimeoutService`, recruiter endpoints ([arc42 5.2.8](../arc42/05-building-block-view.md#528-screening-api)), screening panel, run page with polling and assessments in the app, latest assessment in the pipeline (task 14) |
| Shortlist review | `ShortlistProposal.Accept()`/`Dismiss()`, `ShortlistReviewService`, `/shortlist-proposals/{id}` endpoints ([arc42 5.2.9](../arc42/05-building-block-view.md#529-shortlist-review-api)), shortlist panel with accept and dismiss dialogs on the run page (task 15) |
| Fairness audit | `FairnessAuditRun`, `CounterfactualPair`, `FairnessResult` and `FairnessStatistics` in `Core.Domain`, `CounterfactualGenerator` with the diff checks in `SyntheticData`, report endpoints and audit list and report pages in the app (task 16). Audits are started from the web app (start dialog with presets, budget, API estimate and confirmation), run by `FairnessAuditHostedService` in the API one at a time with their own budget and outside the daily screening budget, show their progress and can be cancelled; orchestration in `Core.Application` behind the `IAuditPairSource` port, console host removed ([arc42 5.2.10](../arc42/05-building-block-view.md#5210-fairness-audit-api), [5.6](../arc42/05-building-block-view.md#56-level-2--fairness-audit-execution), [ADR-016](../arc42/adr/ADR-016-fairness-audit-runs-in-the-api.md)) (task 28). The role `Auditor` owns the feature, with its own policy, demo user and area `/auditor` and the shared sign-in page `/login`; the recruiter, the MCP server and the assistant have no audit data ([ADR-021](../arc42/adr/ADR-021-separate-auditor-role.md)) (task 34) |
| Security verification | Authorisation matrix over all endpoints, injection corpus with attack-free twins, agent scope, canary and log hygiene tests, nginx security headers (CSP without inline scripts), source scans, recorded-response scenarios against the real Claude Code CLI with a fake model, SDK configuration snapshot ([arc42 8.5.3](../arc42/08-crosscutting-concepts.md#853-verification), [8.4.6](../arc42/08-crosscutting-concepts.md#846-browser-security-headers)) (task 17) |
| Documentation | Repository [`README.md`](../../README.md) (setup, URLs, audit, tests), [`scripts/init-env.sh`](../../scripts/init-env.sh) and `.ps1` (generate the secrets of `.env`) and the [demo walkthrough](../demo.md) (task 18) |
| Shared libraries | `ClippyJobs.Common.Abstractions` (contracts and exceptions, no packages) and `ClippyJobs.Common` (hosting implementations), the contracts used by Core and the MCP server, the implementations by all .NET hosts. The identity provider has the same Domain, Application and Infrastructure layering as Core ([ADR-014](../arc42/adr/ADR-014-common-libraries-abstractions-and-implementation.md), [arc42 5.4](../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider)) (task 26) |
| Code conventions | No `params` in the API code, enforced by a source scan in `SourceHygieneTests` ([arc42 2.4](../arc42/02-architecture-constraints.md#24-conventions), [8.5.3](../arc42/08-crosscutting-concepts.md#853-verification)) (task 27) |
| Configurable settings | Rate-limit, fairness-audit and CV settings pass through `docker-compose.yml`, every optional setting is listed in `.env.example`, the public submission limit is relaxed in compose ([arc42 7.2](../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.4.4](../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) (task 19) |
| Re-application | A CV can apply again once the earlier application is `Rejected` (filtered unique index, `GET /public/cvs?jobPostingId=` with `alreadyApplied`, disabled CVs on the apply page) ([ADR-015](../arc42/adr/ADR-015-one-active-application-per-cv-and-posting.md), [arc42 5.2.5](../arc42/05-building-block-view.md#525-public-api)) (task 20) |
| Assessment in the drawer | `assessment` in `GET /applications/{id}` (the full latest assessment, same selection as the card), "Agent assessment" section with the reused assessment card and a link to the run in the drawer ([arc42 5.2.6](../arc42/05-building-block-view.md#526-pipeline-api), [5.5](../arc42/05-building-block-view.md#55-level-2--clippyjobsapp)) (task 21) |
| Undo shortlist | `JobApplication.Unshortlist()` back to `Assessed` or `New`, `POST /applications/{id}/unshortlist` with an optional audited reason, `hasAssessment` in the pipeline list and detail, "Back to assessed"/"Back to new" with a dialog and the "Assessed by agent" badge in the app ([arc42 8.1](../arc42/08-crosscutting-concepts.md#candidate-pipeline), [5.2.6](../arc42/05-building-block-view.md#526-pipeline-api)) (task 22) |
| Recruiter dashboard | `GET /dashboard` (`DashboardQueryService`, `DashboardReader`), the daily budget rule extracted into `DailyBudgetService`, the agent status relay `IAgentClient.GetStatusAsync` (agent `GET /health`, 2 s, no retry) behind `AgentStatusService` and `GET /agent-status`, the dashboard page at `/recruiter` and the agent status chip on the screening panel, which rechecks every 30 s and disables Start when the agent cannot screen ([arc42 5.2.11](../arc42/05-building-block-view.md#5211-dashboard-api), [5.5](../arc42/05-building-block-view.md#dashboard-ui)) (task 23) |
| Browser tab icon | The brand paperclip as tab, bookmark and home-screen icon, linked from `index.html` ([arc42 5.5](../arc42/05-building-block-view.md#55-level-2--clippyjobsapp)) (task 24) |
| Header alignment | The brand name defines the brand's baseline, and both shell headers align their text to it ([arc42 5.5](../arc42/05-building-block-view.md#55-level-2--clippyjobsapp)) (task 25) |
| MCP server | `ClippyJobs.McpServer.Api`, `.Application`, `.Domain` and `.Infrastructure` (compose service `mcp`, `Dockerfile.mcp`, `backend` network only): read-only MCP tools over the recruiter endpoints with an exchanged, read-only token of the recruiter and over the bundled documentation, service key `MCP_SERVICE_API_KEY`, token bucket per recruiter under a global ceiling, allow-list projections of CV-bearing DTOs, result and time limits, `GET /screening-runs` in the API, tests in `ClippyJobs.McpServer.Tests`, `.Domain.Tests`, `.Application.Tests` and `.Infrastructure.Tests`, layered like Core and the IdP in task 32, tokens validated at the MCP server and the rate-limit key the verified `sub` in task 33 stage 1, audience `clippyjobs-mcp` and the cached exchange for the API in stage 2d ([arc42 5.7](../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp), [ADR-017](../arc42/adr/ADR-017-read-only-mcp-server.md)) (tasks 29, 32, 33) |
| AI assistant | Assistant mode of the agent service (`POST /assistant`: the 12 read-only MCP tools only, the exchanged MCP token and the MCP key only in the CLI environment, per-question limits, `prompts/assistant.md`, output checks), `POST /assistant/chat` in the API (`AssistantService`, `HttpAssistantClient`, `Assistant` bucket per recruiter), a longer nginx read timeout for that path, and the assistant panel in the recruiter layout; nothing of a conversation is stored ([arc42 5.2.12](../arc42/05-building-block-view.md#5212-assistant-api), [5.3](../arc42/05-building-block-view.md#assistant-mode), [5.5](../arc42/05-building-block-view.md#assistant-ui), [8.4.8](../arc42/08-crosscutting-concepts.md#848-ai-assistant), [ADR-018](../arc42/adr/ADR-018-ai-assistant-read-only-advisor.md)) (task 30) |
| Missing | Nothing from the task list. Tasks 01 to 36 are done; acceptance criteria that could not be verified are left unticked with a note in their task file. |

## Task Order

| # | Task | Branch | Depends on | Area | Status |
|---|------|--------|------------|------|--------|
| 01 | [Solution structure](tasks/01-solution-structure.md) | `feature/solution-structure` | – | API | Done |
| 02 | [CI pipeline](tasks/02-ci-pipeline.md) | `feature/ci-pipeline` | 01 | API, App | Done |
| 03 | [Logging and error handling](tasks/03-logging-error-handling.md) | `feature/logging-error-handling` | 01 | API | Done |
| 04 | [Database, EF Core and auditing](tasks/04-database-dbup-efcore.md) | `feature/database-dbup-efcore` | 03 | API, infra | Done |
| 05 | [App shell, routing and translations](tasks/05-app-shell-routing.md) | `feature/app-shell-routing` | 02 | App | Done |
| 06 | [Identity provider and authorisation](tasks/06-identity-provider-auth.md) | `feature/identity-provider-auth` | 04, 05 | IdP, API, App | Done |
| 07 | [Job postings](tasks/07-job-postings.md) | `feature/job-postings` | 06 | API, App | Done |
| 08 | [Synthetic data library](tasks/08-synthetic-data-library.md) | `feature/synthetic-data-library` | 07 | API | Done |
| 09 | [CV registration pipeline](tasks/09-cv-registration-pipeline.md) | `feature/cv-registration-pipeline` | 08 | API | Done |
| 10 | [Careers portal](tasks/10-careers-portal.md) | `feature/careers-portal` | 09 | API, App | Done |
| 11 | [Candidate pipeline](tasks/11-candidate-pipeline.md) | `feature/candidate-pipeline` | 10 | API, App | Done |
| 12 | [Agent tool endpoints](tasks/12-agent-tool-endpoints.md) | `feature/agent-tool-endpoints` | 11 | API | Done |
| 13 | [Agent service](tasks/13-agent-service.md) | `feature/agent-service` | 12 | Agent | Done |
| 14 | [Screening runs](tasks/14-screening-runs.md) | `feature/screening-runs` | 13 | API, App | Done |
| 15 | [Shortlist review](tasks/15-shortlist-review.md) | `feature/shortlist-review` | 14 | API, App | Done |
| 16 | [Fairness audit](tasks/16-fairness-audit.md) | `feature/fairness-audit` | 14 | API, App | Done |
| 17 | [Agent security verification](tasks/17-agent-security-verification.md) | `feature/agent-security-verification` | 10, 15 | API, Agent | Done |
| 18 | [README and demo](tasks/18-readme-and-demo.md) | `feature/readme-and-demo` | all | Docs | Done |
| 19 | [Configurable settings and rate limits](tasks/19-configurable-settings-and-rate-limits.md) | `feature/configurable-settings` | 18 | Infra, Docs | Done |
| 20 | [Re-application after rejection](tasks/20-reapply-after-rejection.md) | `feature/reapply-after-rejection` | 18 | API, App | Done |
| 21 | [Assessment in the application drawer](tasks/21-assessment-in-application-drawer.md) | `feature/assessment-in-drawer` | 18 | API, App | Done |
| 22 | [Undo shortlist](tasks/22-undo-shortlist.md) | `feature/undo-shortlist` | 21 | API, App | Done |
| 23 | [Recruiter dashboard](tasks/23-recruiter-dashboard.md) | `feature/recruiter-dashboard` | 18 | API, App | Done |
| 24 | [Browser tab icon](tasks/24-browser-tab-icon.md) | `feature/browser-tab-icon` | 18 | App | Done |
| 25 | [Header alignment](tasks/25-header-alignment.md) | `feature/header-alignment` | 18 | App | Done |
| 26 | [Identity provider layering and Common libraries](tasks/26-identity-provider-layering.md) | `feature/idp-layering` | 18 | IdP, API | Done |
| 27 | [Remove `params` from the code](tasks/27-remove-params.md) | `feature/remove-params` | 18 | API | Done |
| 28 | [Fairness audits from the web app](tasks/28-fairness-audits-in-web-app.md) | `feature/fairness-audits-in-web-app` | 23 | API, App | Done |
| 29 | [MCP server](tasks/29-mcp-server.md) | `feature/mcp-server` | 23 | MCP | Done |
| 30 | [AI assistant for the recruiter](tasks/30-ai-assistant.md) | `feature/ai-assistant` | 29 | API, Agent, App | Done |
| 31 | [Identity provider: minimal endpoint and command services](tasks/31-idp-endpoints-and-commands.md) | `feature/idp-endpoints-and-commands` | 26 | IdP | Done |
| 32 | [MCP server layering](tasks/32-mcp-server-layering.md) | `feature/mcp-layering` | 29, 26 | MCP | Done |
| 33 | [MCP token validation and exchange](tasks/33-mcp-token-validation-and-exchange.md) | `feature/mcp-oauth` | 29, 30, 31, 32 | MCP, IdP, API | Done ([ADR-019](../arc42/adr/ADR-019-mcp-validated-audience-bound-tokens.md)) |
| 34 | [Auditor role for the fairness audit](tasks/34-auditor-role.md) | `feature/auditor-role` | 28, 30, 33, 35 | IdP, API, MCP, Agent, App | Done |
| 35 | [Demo users in Microsoft Identity](tasks/35-microsoft-identity-demo-users.md) | `feature/identity-demo-users` | 31, 33 | IdP, Infra | Done |
| 36 | [Own database login for the API](tasks/36-api-database-login.md) | `feature/api-db-login` | 04, 28 | API, Infra | Done |
| 37 | [Authorization code flow with PKCE](tasks/37-authorization-code-flow.md) | `feature/authorization-code-flow` | 33, 34, 35, 38 | IdP, App, Infra | Done ([ADR-023](../arc42/adr/ADR-023-authorization-code-flow-with-pkce.md)) |
| 38 | [HTTPS only](tasks/38-https-only.md) | `feature/https-only` | 33, 34 | App, API, IdP, MCP, Agent, Infra | Done ([ADR-022](../arc42/adr/ADR-022-https-only-with-local-ca.md)) |

## Dependency Graph

```mermaid
flowchart LR
    t01["01 solution-structure"] --> t02["02 ci-pipeline"]
    t01 --> t03["03 logging-error-handling"]
    t03 --> t04["04 database-dbup-efcore"]
    t02 --> t05["05 app-shell-routing"]
    t04 --> t06["06 identity-provider-auth"]
    t05 --> t06
    t06 --> t07["07 job-postings"]
    t07 --> t08["08 synthetic-data-library"]
    t08 --> t09["09 cv-registration-pipeline"]
    t09 --> t10["10 careers-portal"]
    t10 --> t11["11 candidate-pipeline"]
    t11 --> t12["12 agent-tool-endpoints"]
    t12 --> t13["13 agent-service"]
    t13 --> t14["14 screening-runs"]
    t14 --> t15["15 shortlist-review"]
    t14 --> t16["16 fairness-audit"]
    t10 --> t17["17 agent-security-verification"]
    t15 --> t17
    t16 --> t18["18 readme-and-demo"]
    t17 --> t18
    t18 --> t19["19 configurable-settings"]
    t18 --> t20["20 reapply-after-rejection"]
    t18 --> t21["21 assessment-in-drawer"]
    t21 --> t22["22 undo-shortlist"]
    t18 --> t23["23 recruiter-dashboard"]
    t18 --> t24["24 browser-tab-icon"]
    t18 --> t25["25 header-alignment"]
    t18 --> t26["26 idp-layering"]
    t18 --> t27["27 remove-params"]
    t23 --> t28["28 fairness-audits-in-web-app"]
    t23 --> t29["29 mcp-server"]
    t29 --> t30["30 ai-assistant"]
    t26 --> t31["31 idp-endpoints-and-commands"]
    t29 --> t32["32 mcp-server-layering"]
    t26 --> t32
    t30 --> t33["33 mcp-token-validation-and-exchange"]
    t31 --> t33
    t32 --> t33
    t28 --> t34["34 auditor-role"]
    t30 --> t34
    t33 --> t34
    t31 --> t35["35 identity-demo-users"]
    t33 --> t35
    t35 --> t34
    t04 --> t36["36 api-db-login"]
    t28 --> t36
    t33 --> t37["37 authorization-code-flow"]
    t34 --> t37
    t35 --> t37
    t33 --> t38["38 https-only"]
    t34 --> t38
    t38 --> t37
```

### Parallel Work

Tasks that share no dependency path can run in parallel on separate branches:

| After | Can run in parallel |
|-------|---------------------|
| 01 | 02, 03 |
| 03 + 02 | 04, 05 |
| 14 | 15, 16 |
| 18 | 19, 20, 21, 23, 24, 25, 26, 27 (22 after 21) |
| 23 | 28, 29 (30 after 29) |
| 26 | 31 |
| 29 + 26 | 32 |
| 30 + 31 + 32 | 33 |
| 31 + 33 | 35 |
| 04 + 28 | 36 (not at the same time as 35: both change the migrator and the set-up scripts) |
| 28 + 30 + 33 + 35 | 34 |
| 33 + 34 | 38 |
| 33 + 34 + 35 + 38 | 37 |

Task 13 can start in parallel with 12 once the HTTP contract of the agent endpoints ([`contracts/agent-tools.md`](contracts/agent-tools.md)) is merged or agreed. Task 13 then tests against a fake API.

## Conventions for Every Task

### Workflow

1. Branch from the latest `test` using the branch name from the task (git rules: [`CLAUDE.md`](../../CLAUDE.md#git--pull-requests)).
2. Read the arc42 sections listed in the task and the [code conventions](../arc42/02-architecture-constraints.md#24-conventions) before writing code.
3. Domain logic is written **test-first**: write the failing test, implement, refactor.
4. Make small, meaningful commits. Push and open a pull request into `test`.
5. If the implementation changes the architecture, update the affected `docs/arc42` section in the same PR. A new key decision needs a new ADR.

### Cross-cutting Rules Used by All Tasks

| Topic | Rule | Source |
|-------|------|--------|
| Packages | Free licences only | [arc42 2.1](../arc42/02-architecture-constraints.md#21-technical-constraints) |
| Errors | Throw `FriendlyException` with a code, and add the code to both translation files | [arc42 8.7](../arc42/08-crosscutting-concepts.md#87-error-handling) |
| Audit trail | Automatic via the interceptor. Services do not write audit entries. Tests assert that the entry exists. | [arc42 8.11](../arc42/08-crosscutting-concepts.md#811-auditing) |
| Limits and rate limiting | Values and algorithm (token bucket) | [arc42 8.4.4](../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) |
| UI texts | Every visible text is a translation key in `en.json` and `pl.json` | [arc42 2.4](../arc42/02-architecture-constraints.md#24-conventions) |

### Repository Layout (target)

```
ClippyJobsApi/
  ClippyJobsApi.slnx
  Directory.Build.props
  src/
    ClippyJobs.Api/
    ClippyJobs.Core.Domain/
    ClippyJobs.Core.Application/
    ClippyJobs.Core.Infrastructure/
    ClippyJobs.Common.Abstractions/               # shared contracts and exceptions, no packages
    ClippyJobs.Common/                            # shared: Serilog, correlation id, ErrorHandlingMiddleware, token exchange client
    ClippyJobs.IdentityProvider.Api/
    ClippyJobs.IdentityProvider.Application/
    ClippyJobs.IdentityProvider.Domain/
    ClippyJobs.IdentityProvider.Infrastructure/
    ClippyJobs.DbMigrator/
    ClippyJobs.SyntheticData/                     # CV generator, PDF renderer, demo catalogue, seeder, audit pair builder
    ClippyJobs.McpServer.Api/                     # clippyjobs-mcp host: MCP endpoint, guard, rate-limit partition
    ClippyJobs.McpServer.Application/             # thin tool use cases
    ClippyJobs.McpServer.Domain/                  # ports and pure rules
    ClippyJobs.McpServer.Infrastructure/          # API client, JSON, documentation, key check, DI
  tests/
    ClippyJobs.Core.Domain.Tests/
    ClippyJobs.Core.Application.Tests/
    ClippyJobs.Common.Abstractions.Tests/
    ClippyJobs.IdentityProvider.Domain.Tests/
    ClippyJobs.IdentityProvider.Application.Tests/
    ClippyJobs.Api.IntegrationTests/
    ClippyJobs.IdentityProvider.Tests/
    ClippyJobs.McpServer.Domain.Tests/
    ClippyJobs.McpServer.Application.Tests/
    ClippyJobs.McpServer.Infrastructure.Tests/
    ClippyJobs.McpServer.Tests/                   # integration and contract suite
    ClippyJobs.TestSupport/                       # shared SQL Server Testcontainers fixture
    ...
ClippyJobsAgent/          # Python service clippyjobs-agent
ClippyJobsApp/            # Angular app
docker-compose.yml        # HTTPS: app on host port 8443, api 5001, idp 5002; mssql 14330
certificates/             # job that creates the local certificates
.env.example
scripts/init-env.sh       # and init-env.ps1: fill the secrets of .env
README.md
docs/demo.md
```

### Route Prefixes

nginx strips the `/api` prefix (`/api/x` → `https://api:8443/x`). arc42 shows paths as the browser sees them (`/api/public/...`). In the API code, endpoint groups are therefore mapped **without** `/api`:

| As seen by the browser (arc42) | Mapped in `ClippyJobs.Api` | Policy |
|--------------------------------|-----------------------------|--------|
| `/api/public/*` | `/public/*` | anonymous + rate limit |
| `/api/*` (recruiter) | `/job-postings`, `/applications`, … | `Recruiter` |
| `/api/agent/*` | `/agent/*` | `Agent` |
| `/api/fairness-audits/*`, `/api/job-postings/{id}/fairness-audits` | without `/api` | `Auditor` |

The agent service calls the API directly on the internal network (`https://api:8443/agent/...`), not through nginx.

### Definition of Done (all tasks)

- [ ] Acceptance criteria of the task met.
- [ ] Tests added: unit tests for domain logic (test-first), integration tests for endpoints, component and service tests for the Angular parts.
- [ ] CI green (lint, type checking, tests) once task 02 is merged.
- [ ] No secrets committed. New settings added to `.env.example` and to [arc42 7.2](../arc42/07-deployment-view.md#72-configuration-and-secrets).
- [ ] New error codes and UI texts translated in `en.json` and `pl.json`.
- [ ] Only free-licence packages added, and the third-party notices updated where needed ([arc42 2.1](../arc42/02-architecture-constraints.md#21-technical-constraints)).
- [ ] `docker compose up --build` still starts the system.
- [ ] arc42 updated if the architecture changed.
- [ ] Pull request into `test` with a summary and a test plan.

### Task File Structure

Each task file contains: branch, dependencies, arc42 references, goal, scope, a step-by-step recipe split into **API** / **App** / **Agent** parts where relevant, acceptance criteria and tests.
