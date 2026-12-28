# 5. Building Block View

[← Back to contents](README.md)

## 5.1 Level 1 – System Containers

```mermaid
flowchart TB
    candidate["👤 Candidate"]
    recruiter["👤 Recruiter"]
    auditor["👤 Auditor"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA, nginx]<br/>Careers portal, recruiter panel, auditor area"]
        idp["ClippyJobs.IdentityProvider<br/>[ASP.NET Core, OpenIddict]<br/>Users, clients, roles, JWT"]
        api["ClippyJobs.Api<br/>[ASP.NET Core minimal API]<br/>Public, recruiter, auditor and agent endpoints"]
        core["ClippyJobs.Core.*<br/>[.NET libraries]<br/>Domain, Application, Infrastructure"]
        common["ClippyJobs.Common.*<br/>[.NET libraries]<br/>Abstractions, hosting implementations"]
        migr["ClippyJobs.DbMigrator<br/>[.NET console, DbUp]<br/>Schemas + seed execution"]
        synth["ClippyJobs.SyntheticData<br/>[.NET library]<br/>CV templates, dictionaries, PDF, seeder"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]<br/>Agent loop + tools"]
        mcp["clippyjobs-mcp<br/>[ASP.NET Core, MCP C# SDK]<br/>Read-only tools for AI clients"]
        db[("MS SQL")]
    end
    anthropic["Anthropic API"]

    candidate --> app
    recruiter --> app
    auditor --> app
    app --> api
    app --> idp
    api --> core
    api --> synth
    migr --> db
    migr --> synth
    synth --> core
    core --> db
    core --> common
    idp --> db
    idp --> common
    api --> agent
    agent --> api
    agent --> idp
    agent --> anthropic
    agent --> mcp
    mcp --> api
    mcp --> common
```

| Building block | Responsibility | Kind |
|----------------|----------------|------|
| `ClippyJobsApp` | Public part (no sign-in): careers portal with published postings and the application form (choice of a predefined CV). Recruiter panel (signed in): postings, pipeline (kanban), CVs, screening results with justifications and flags, shortlist, the AI assistant panel. Auditor area (signed in): fairness audits and their reports. English and Polish UI. | Frontend |
| `ClippyJobs.Api` | HTTP host with four endpoint groups: `/api/public/*` (anonymous, rate limited), `/api/*` (`Recruiter` policy), the fairness audit ([5.2.10](#5210-fairness-audit-api), `Auditor` policy) and `/api/agent/*` (`Agent` policy). JWT validation, policy-based authorisation, input validation, `ErrorHandlingMiddleware`. Hosts the run-timeout and the fairness audit background services ([5.6](#56-level-2--fairness-audit-execution)). Delegates to `Core.Application` services and contains no domain logic. | Host (core) |
| `ClippyJobs.Core.Domain` | Entities (rich entities), value objects, domain rules, repository and port interfaces. | Library (core) |
| `ClippyJobs.Core.Application` | Use-case services: orchestrating entity and port calls, transactions (Unit of Work), mapping to DTOs. | Library (core) |
| `ClippyJobs.Core.Infrastructure` | `ClippyJobsDbContext` and EF Core mappings, audit interceptor, repository implementations, `HttpAgentClient`, `HttpAssistantClient`, `PdfCvTextExtractor`, `RuleBasedCvSanitizer`, `SystemClock`, DI registration. | Library (core) |
| `ClippyJobs.IdentityProvider.*` | Separate host with its own Domain, Application and Infrastructure projects, independent of Core and of the business domain ([5.4](#54-level-2--clippyjobsidentityprovider)). Authenticates users and clients and issues JWTs with their roles. | Host and libraries (non-core) |
| `ClippyJobs.Common.Abstractions` | Contracts and base types shared by the Domain and Application layers of Core and the MCP server: `Entity<T>`, `IAggregateRoot`, `IAggregateMember`, `IRepository<T>`, `IUnitOfWork`, `IClock`, `ConcurrencyConflictException`, `UniqueConstraintViolationException`, `FriendlyException` and its subclasses, `FieldErrorCollector`. No packages ([ADR-014](adr/ADR-014-common-libraries-abstractions-and-implementation.md)). | Library (shared) |
| `ClippyJobs.Common` | Implementations for all .NET hosts (including the IdP) and Infrastructure projects: Serilog setup, correlation id, `ErrorHandlingMiddleware`, forwarded headers and the token bucket rate limiter, partitioned per client IP, per route value or by a key the host supplies, or one global bucket as a ceiling ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), and `TokenExchangeClient`, the [token exchange](#token-exchange) client of the API and the MCP server, and `TokenClockSkew`, the margin both allow after the expiry of a token ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). Has packages, so Domain and Application never reference it. No domain code and no reference to Core: hosts register their own exception mappings ([8.7](08-crosscutting-concepts.md#87-error-handling)). | Library (shared) |
| `ClippyJobs.DbMigrator` | Executes the DbUp scripts for the Core schema and the `idp` schema, then creates the demo users (`DemoUserSeeder`, [8.2](08-crosscutting-concepts.md#82-persistence)) and (when `SEED_SYNTHETIC_DATA=true`) runs the seeder from `ClippyJobs.SyntheticData`. | Console (non-core) |
| `ClippyJobs.SyntheticData` | CV and posting templates, protected-attribute dictionaries, rendering CVs to PDF, counterfactual variant generator, the pair builder of the fairness audit (`AuditPairSource : IAuditPairSource`, [5.6](#56-level-2--fairness-audit-execution)) and demo-data seeder ([8.10](08-crosscutting-concepts.md#810-synthetic-data)). | Library (non-core) |
| `clippyjobs-agent` | HTTP server accepting run requests and assistant questions, Claude Agent SDK configuration (system prompt, tools, limits), reporting the run outcome to the API, answering a recruiter's question with the read-only tools of `clippyjobs-mcp` ([5.3](#53-level-2--clippyjobs-agent)). | Service (non-core) |
| `ClippyJobs.McpServer.Api` (`clippyjobs-mcp`) | Read-only MCP server for AI clients: tools over the recruiter endpoints of the API, called with an exchanged token of the recruiter, and over the bundled documentation ([5.7](#57-level-2--clippyjobs-mcp), [ADR-017](adr/ADR-017-read-only-mcp-server.md)). The host speaks the MCP protocol only and delegates to `McpServer.Application`. | Host (non-core) |
| `ClippyJobs.McpServer.Application` | The use cases of the MCP tools ([5.7](#57-level-2--clippyjobs-mcp)). | Library (non-core) |
| `ClippyJobs.McpServer.Domain` | The ports and the pure rules of the MCP server ([5.7](#57-level-2--clippyjobs-mcp)). Depends on `Common.Abstractions` only. | Library (non-core) |
| `ClippyJobs.McpServer.Infrastructure` | The adapters of the MCP server and its only service registration ([5.7](#57-level-2--clippyjobs-mcp)). | Library (non-core) |

.NET project dependencies (hosts reference only `Core.Infrastructure`, which brings `Application` and `Domain` transitively, the API also `SyntheticData` for the fairness audit, and the migrator also `SyntheticData` and `IdentityProvider.Infrastructure` for the demo users; the IdP host references its own `Infrastructure` and `Application`; the MCP server host its own `Infrastructure` and `Application` and `Common`, and it reaches Core through the API):

```mermaid
flowchart BT
    abstractions["Common.Abstractions"]
    common["Common"]
    domain["Core.Domain"]
    application["Core.Application"]
    infra["Core.Infrastructure"]
    api["Api"]
    migr["DbMigrator"]
    synth["SyntheticData"]
    idomain["IdentityProvider.Domain"]
    iapp["IdentityProvider.Application"]
    iinfra["IdentityProvider.Infrastructure"]
    ihost["IdentityProvider.Api"]
    mdomain["McpServer.Domain"]
    mapp["McpServer.Application"]
    minfra["McpServer.Infrastructure"]
    mcphost["McpServer.Api"]

    domain --> abstractions
    application --> domain
    infra --> application
    infra --> common
    api --> infra
    api --> synth
    synth --> application
    migr --> infra
    migr --> synth
    migr --> iinfra
    iapp --> idomain
    iinfra --> iapp
    ihost --> iapp
    ihost --> iinfra
    ihost --> common
    mdomain --> abstractions
    mapp --> mdomain
    minfra --> mapp
    minfra --> common
    mcphost --> mapp
    mcphost --> minfra
    mcphost --> common
```

`Common.Abstractions` has no package references and is the only shared project that Domain and Application layers reference. `Core.Domain`, `IdentityProvider.Domain` and `McpServer.Domain` depend on nothing else, including EF Core. The IdP and MCP server projects do not depend on Core ([5.4](#54-level-2--clippyjobsidentityprovider), [5.7](#57-level-2--clippyjobs-mcp)).

## 5.2 Level 2 – ClippyJobs.Core

### 5.2.1 Domain Modules

```mermaid
flowchart LR
    subgraph domain["Core.Domain"]
        jobs["Jobs<br/>JobPosting, JobRequirement"]
        cand["Candidates<br/>Candidate, CvDocument"]
        pipe["Pipeline<br/>Application, PipelineStage"]
        scr["Screening<br/>ScreeningRun, Assessment,<br/>RequirementEvidence, ShortlistProposal"]
        fair["Fairness<br/>FairnessAuditRun, CounterfactualPair,<br/>FairnessResult"]
        aud["Auditing<br/>AuditLogEntry, IHasAuditReason"]
        ports["Ports<br/>IAgentClient, IScreeningReader,<br/>IDashboardReader, ICvTextExtractor, ICvSanitizer,<br/>ICurrentActorAccessor, IAuditPairSource<br/>(IRepository&lt;T&gt;, IUnitOfWork, IClock<br/>come from Common.Abstractions)"]
    end
    pipe --> jobs
    pipe --> cand
    scr --> pipe
    fair --> scr
```

| Module | Key entities and behaviour |
|--------|----------------------------|
| Jobs | `JobPosting`: `Create()`, `Edit()`, `AddRequirement()`, `RemoveRequirement()`, `Publish()`, `Close()`. A posting cannot be published without a mandatory requirement, the last mandatory requirement of a published posting cannot be removed, and a closed posting cannot change at all. Only `Published` postings accept applications. Limits: title 200, description 4000 and requirement description 500 characters, weight 1 to 5. Violations throw `FriendlyException`s ([codes](#524-recruiter-api)). `JobRequirement`: description, kind (`Mandatory`/`NiceToHave`), weight, position (insertion order). |
| Candidates | `Candidate`: unique `CvName` (value object: lowercase letters, digits and single hyphens, at most 100 characters), `IsSynthetic` always `true`, `IsAuditOnly` (CVs registered by the fairness audit, [8.10](08-crosscutting-concepts.md#810-synthetic-data)), created by `Register()` when a CV is seeded. It cannot be registered before the CV is sanitised. `CvDocument`: `OriginalPdf`, `ExtractedText` (visible text), `SanitizedText`, `Flags` (`HiddenText`, `InstructionPattern`, `InvisibleCharacters`), `AttachSanitized()`, `IsSuspicious`. The PDF file and unsanitised text never reach the agent. Candidate changes are audited, the CV content is not copied into the audit trail. |
| Pipeline | `Application` (candidate × posting, at most one active, not `Rejected`, per pair, [ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md); the class is named `JobApplication` because `Application` clashes with the `Core.Application` namespace): `Stage`, `Purpose` (`Recruitment`/`FairnessAudit`), `SubmittedAt`, `ReferenceNumber` (10 random characters of the Crockford base32 alphabet, not sequential), `RejectionReason`, `MarkAssessed()` (`New → Assessed`, a no-op in every other stage, [8.1](08-crosscutting-concepts.md#candidate-pipeline)), `Shortlist(actor)`, `Unshortlist(actor, hasAssessment, reason?)`, `MoveTo(stage, actor)`, `Reject(actor, reason)`. Its `AuditReason` is the reason of the change being saved ([8.11](08-crosscutting-concepts.md#811-auditing)). `Submit()` creates an application in stage `New` and requires a published posting unless the purpose is `FairnessAudit`. Enforces the allowed transitions and the recruiter-only rule ([8.1](08-crosscutting-concepts.md#candidate-pipeline)). |
| Screening | `ScreeningRun` (aggregate root): job posting, purpose, mode (`Shortlist`/`SingleAssessment`), requested number of CVs, the selected applications (fixed at creation), limits, turns, cost, canary token, status (`Pending` → `Running` → `Completed`/`LimitExceeded`/`Failed`, or `TimedOut`), `Version` (incremented by every change, see [5.2.7](#527-agent-api)); `Start()`, `EnsureAcceptsToolCalls()` (only `Running`), `Includes()`, `EnsureNotAssessed()`, `RecordAssessment()`, `EnsureCanPropose()`, `ProposeShortlist()`, `Complete()`, `Fail()`, `TimeOut()`. `Assessment`: score 0–100, recommendation (`Shortlist`/`Hold`/`NotRecommended`), rationale, `RequiresHumanReview`, list of `RequirementEvidence` (requirement, level `Met`/`Partial`/`NotMet`, CV quote). `ShortlistProposal`: the agent's ranked proposal, status `PendingReview` → `Accepted`/`Dismissed`. `Accept(selectedApplicationIds, runApplicationIds, actor, clock)` and `Dismiss(actor, reason, clock)` are recruiter-only and allowed once; the run decides through `AcceptProposal()` and `DismissProposal()`, which also require a final run status and increment `Version` ([5.2.9](#529-shortlist-review-api)); `WasModified`, `DecisionReason` and `DecidedAt` record the decision, and the proposal is its own `IHasAuditReason` ([8.11](08-crosscutting-concepts.md#811-auditing)). Assessments and the proposal are `IAggregateMember`s of the run. |
| Fairness | `FairnessAuditRun` (aggregate root): posting, attributes, pairs per attribute, repetitions, number of A/A control pairs, seed, budget and spent cost, progress (`AssessmentsPlanned`: both versions of every pair × repetitions, `PlannedAssessments()`, which the estimate uses too; `AssessmentsDone`: assessment runs ended), status (`Running` → `Completed`/`Incomplete`/`Failed`); `AddPair()`, `BeginAssessments()` (replans from the pairs that were built), `RecordProgress(done, spent)`, `RecordOutcome()`, `Conclude(thresholds, spent, incomplete, clock)` (statistics per attribute, one Holm correction over both tests and all attributes, alarm rule of [8.8](08-crosscutting-concepts.md#88-fairness-audit-concept)), `Fail()`. `CounterfactualPair`: the attribute (`null` for an A/A pair), base and variant application, their values (`Male`/`Female`, years of birth, `Polish`/`Ukrainian`…), the aggregated outcome of both versions (assessments made, median score, majority decision) and a position. `FairnessResult`: pairs, discordant counts, rates, medians, effects, raw and adjusted p-values, the A/A noise, `Alarm` and `InsufficientPower`. Pairs and results are `IAggregateMember`s. `FairnessStatistics` (exact McNemar, Wilcoxon signed-rank, Holm, median) is a pure static class in the same module, `ProtectedCharacteristic` is the enum of the three attributes (`Attribute` would clash with the .NET naming rule CA1711). `IAuditRunReader` reads the progress of the audit's assessment runs and the assessments of an interrupted audit. `IAuditPairSource` builds the pairs of an audit (implemented in `ClippyJobs.SyntheticData`, which references Core, so Core reaches the CV generator only through this port). |
| Auditing | `AuditLogEntry`, written automatically ([8.11](08-crosscutting-concepts.md#811-auditing)). |

### 5.2.2 Application Services (Core.Application)

Services are small and map to use cases. Examples:

| Service | Use case |
|---------|----------|
| `JobPostingService` | Create a posting, edit it, add and remove requirements, publish, close, read and list (returns DTOs, saves through `IUnitOfWork`) |
| `PublicJobBoardQueryService` | Read published postings (title, description, requirement text and kind, no weights or counts) and the names of the available CVs for the careers portal, for a given posting with `alreadyApplied` per CV ([5.2.5](#525-public-api)) |
| `CvRegistrationService` | Register a PDF CV under a unique name (seeder, fairness audit, which registers audit-only CVs): extract text (`ICvTextExtractor`), sanitise (`ICvSanitizer`), create `Candidate` and `CvDocument` |
| `ApplicationSubmissionService` | Apply with a registered CV (`cvName`) to a posting and create an `Application` (`ApplyAsync` returns the reference number, `SubmitAsync` the application for the fairness audit). A posting that is unknown or not published is `404` for candidates, so draft postings cannot be discovered. An audit-only CV is `404 cv.not_found` for a `Recruitment` application. |
| `ScreeningRunService` | `StartAsync` (recruiter) and `StartSingleAssessmentAsync` (fairness audit) create a run and send it to the agent (`IAgentClient`), `TimeOutStaleRunsAsync` times out stale runs. Rules, order of checks and codes in [5.2.8](#528-screening-api). |
| `DailyBudgetService` | What the `Recruitment` runs of the current UTC day commit against the daily budget, by the rule of [5.2.8](#528-screening-api) step 3 (`RunBudgetUsage.Committed`), and whether another run fits. Used by `ScreeningRunService` before a start and by the dashboard. Audit runs have their own budget per audit ([5.6](#56-level-2--fairness-audit-execution)). |
| `ScreeningRunQueryService` | Read side of the recruiter's screening pages: eligible count, run history, the latest runs of all postings (for the MCP server, [5.7](#57-level-2--clippyjobs-mcp)), one run with its assessments, evidence and proposal ([5.2.8](#528-screening-api)) |
| `AgentToolService` | Handle agent tool calls: run-scoped reads, accepting assessments and proposals, the completion report ([5.2.7](#527-agent-api)) |
| `AssessmentValidator` | Validate the agent's output ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 5): a pure static function, rules and codes in [5.2.7](#527-agent-api) |
| `ShortlistReviewService` | Read, accept (also with a modified selection) or dismiss a shortlist proposal (recruiter), in one transaction ([5.2.9](#529-shortlist-review-api)) |
| `PipelineService` | List the applications of a posting, read one with its audit history, its latest assessment (mapped by `AssessmentMapper`, shared with `ScreeningRunQueryService`) and original CV, shortlist, step back from the shortlist (looking up whether the application has an assessment), move and reject them. The actor comes from `ICurrentActorAccessor`, so a decision by anyone but the recruiter fails in the domain ([5.2.6](#526-pipeline-api)). |
| `AgentStatusService` | The agent status (`IAgentClient.GetStatusAsync`) for `GET /agent-status` and the dashboard's `agent` block ([5.2.11](#5211-dashboard-api)) |
| `AssistantService` | One question to the AI assistant: validation, the agent status, the exchange of the recruiter's token (`IAssistantTokenExchange`), the call through `IAssistantClient` with the exchanged one, the mapping of failures to codes, and a log line with metadata only ([5.2.12](#5212-assistant-api)) |
| `DashboardQueryService` | The recruiter dashboard in one read: attention lists, pipeline counts, postings, recent runs, today's budget (`DailyBudgetService`) and the agent status (`AgentStatusService`, requested first so its time-out overlaps the queries) ([5.2.11](#5211-dashboard-api)) |
| `FairnessAuditQueryService` | Read side of the fairness report: the list of audits and one audit with its configuration, progress, results and pairs, and the postings to choose from ([5.2.10](#5210-fairness-audit-api)) |
| `FairnessAuditService`, `FairnessAuditRunner`, `AssessmentCollector` | Start, cancel and estimate an audit, end audits interrupted by a stopped API, and run one audit ([5.2.10](#5210-fairness-audit-api), [5.6](#56-level-2--fairness-audit-execution)) |

### 5.2.3 Infrastructure

| Element | Responsibility |
|---------|----------------|
| `ClippyJobsDbContext` + `IEntityTypeConfiguration<T>` | Maps Domain entities onto the schema created by DbUp, backing fields for rich entities |
| `AuditSaveChangesInterceptor` | Writes `AuditLogEntry` rows for changed aggregates ([8.11](08-crosscutting-concepts.md#811-auditing)) |
| `CurrentActorAccessor : ICurrentActorAccessor` | Resolves the actor from the authenticated user's roles, `Candidate` for anonymous requests and `System` outside HTTP requests |
| Repositories (`JobPostingRepository`, `ApplicationRepository`, …) | Implement the repository interfaces from Domain. `JobPostingRepository` loads postings with their requirements. |
| `HttpAgentClient : IAgentClient` | Typed `HttpClient` that sends run requests to `clippyjobs-agent` (`POST /runs`, [5.3](#agent-service-implementation)) with `X-Service-Key` and the correlation id. The standard resilience handler (`Microsoft.Extensions.Http.Resilience`) adds a 10 s timeout per attempt, 30 s in total and two retries with exponential backoff for connection errors, timeouts and `408`/`502`/`504`. `500` and `503` are not retried: the agent answers `503` when it is not configured and `500` for its own bugs. `409` (run already started, after a lost response) counts as accepted (idempotency contract in [5.3](#agent-service-implementation)). Any other failure is an `AgentUnavailableException`, including the Polly rejections of the resilience handler (an attempt or total time-out, an open circuit), which the client translates so the caller always sees `502` and never `500`. **Status relay:** `GetStatusAsync` calls the agent's anonymous `GET /health` with a separate named client (`AgentStatus`): 2 s time-out, no resilience handler (no retry, no circuit breaker), at most 4 KB of answer, no service key, token or correlation header. The answer `200 {"status":"ok","model":"configured"}` is `Ready` (its `assistant` field, [5.3](#assistant-mode), is ignored here), `model: "unconfigured"` is `NotConfigured`, anything else (connection failure, time-out, another status or body) is `Unreachable`, logged as a warning with the exception type and no stack trace on every call. Without its own `AgentService__BaseUrl` or `AgentService__ApiKey` the API cannot start runs, so the status is `NotConfigured` without a call. The status never carries any other detail of the agent. Settings: `AgentService__BaseUrl`, `AgentService__ApiKey` ([7.2](07-deployment-view.md#72-configuration-and-secrets)). |
| `HttpAssistantClient : IAssistantClient` | Typed `HttpClient` for the agent's `POST /assistant` ([5.3](#assistant-mode)) with `X-Service-Key`, the exchanged token in `X-Recruiter-Token` and the correlation id. No resilience handler (a retried question costs twice), the time-out `Assistant__RequestTimeoutSeconds`, at most 64 KB of answer, and no default HTTP client logging, which would put the raw header values (the token) into the log state at Trace level. `504` is a time-out, the agent's codes `assistant.tools_unavailable` and `assistant.answer_withheld` pass on, every other failure is "agent unavailable" ([5.2.12](#5212-assistant-api)). |
| `AssistantTokenExchange : IAssistantTokenExchange` | Exchanges the recruiter's token for one with the audience `clippyjobs-mcp` and the scope `mcp:read` through `TokenExchangeClient` of `ClippyJobs.Common` ([token exchange](#token-exchange)). One attempt with a 2 s time-out ([time-out chain](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)); any failure is `assistant.token_exchange_failed` ([5.2.12](#5212-assistant-api)). Settings: `TokenExchange__*` ([7.2](07-deployment-view.md#72-configuration-and-secrets)). |
| `PdfCvTextExtractor : ICvTextExtractor` | Safe extraction of visible text with PdfPig, with hidden content flagged and active content rejected ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 1) |
| `RuleBasedCvSanitizer : ICvSanitizer` | Deterministic sanitisation and flagging ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 2) |
| `PipelineReader : IPipelineReader`, `AuditTrailReader : IAuditTrailReader` | Read models for the recruiter pipeline (applications with CV name and flags, sanitised text, original PDF, latest assessment; list and detail pick the latest assessment with the same rule) and the audit entries of one entity. Only `Recruitment` applications are visible to the reader, so audit applications never reach the pipeline. |
| `ScreeningReader : IScreeningReader` | Read models for the screening pages: run summaries of a posting or of the latest runs of all postings, with the number of assessed applications, and reference number, CV name and flags of applications. Only `Recruitment` runs and applications are visible. |
| `DashboardReader : IDashboardReader` | Read models of the dashboard: postings with the count of `Recruitment` applications per stage and of those waiting for screening (the same "not in a `Pending` or `Running` run" query as the eligible count, `ApplicationQueries.NotInUnfinishedRun`), recent and stopped runs with their progress and cost, and pending proposals of final runs. Only `Recruitment` applications and runs, no CV name, reference number or text. |
| `FairnessAuditRepository`, `AuditRunReader : IAuditRunReader` | Load an audit with its pairs and results, list audits (newest first) and the audits in `Running`, read the state of audit runs (status, cost, score and recommendation of the single assessment) with fresh queries and the assessments of given audit applications from their finished runs. Only `FairnessAudit` runs are visible to `AuditRunReader`. |
| `SystemClock : IClock` | System time (replaceable in tests) |

### 5.2.4 Recruiter API

Mapped without the `/api` prefix ([nginx strips it](03-context-and-scope.md#32-technical-context)) in the `Recruiter` endpoint group ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). Enums are JSON strings and bodies are camelCase. Every successful call that changes a posting returns the whole posting, so the UI replaces its state from the response.

| Endpoint | Result |
|----------|--------|
| `GET /job-postings?status=` | `200` list of summaries (title, status, dates, requirement count), newest first |
| `GET /job-postings/{id}` | `200` posting with its ordered requirements |
| `POST /job-postings` `{ title, description }` | `201` posting (status `Draft`) |
| `PUT /job-postings/{id}` `{ title, description }` | `200` posting |
| `POST /job-postings/{id}/requirements` `{ description, kind, weight }` | `200` posting |
| `DELETE /job-postings/{id}/requirements/{requirementId}` | `200` posting |
| `POST /job-postings/{id}/publish`, `POST /job-postings/{id}/close` | `200` posting |

Errors of this group ([8.7](08-crosscutting-concepts.md#87-error-handling)):

| Code | Status | When |
|------|--------|------|
| `job_posting.not_found`, `job_posting.requirement_not_found` | 404 | Unknown posting or requirement |
| `job_posting.closed` | 409 | Any change to a closed posting |
| `job_posting.not_draft` / `job_posting.not_published` | 409 | Publish of a posting that is not a draft / close of a posting that is not published |
| `job_posting.no_mandatory_requirement` | 422 | Publish without a mandatory requirement, or removing the last mandatory requirement of a published posting |
| `validation_failed` | 400 | Invalid input. `errors` maps `title`, `description`, `kind` or `weight` to the codes `required`, `too_long` or `out_of_range`. Unknown enum values and malformed bodies give `validation_failed` without field errors. |

### 5.2.5 Public API

The `/public` endpoint group (browser path `/api/public/*`) is anonymous ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). It never starts a screening run and accepts no file upload or contact data.

| Endpoint | Result |
|----------|--------|
| `GET /public/job-postings` | `200` list of published postings (`id`, `title`, `description`), newest first |
| `GET /public/job-postings/{id}` | `200` posting with requirements (`description`, `kind`), `404 job_posting.not_found` for unknown, draft and closed postings |
| `GET /public/cvs` | `200` list of the available CV names (`cvName`). With the optional `jobPostingId` query every item also has `alreadyApplied` (an active application exists for this CV and posting), and an unknown or unpublished posting gives `404 job_posting.not_found` |
| `POST /public/job-postings/{id}/applications` `{ cvName }` | `201 { referenceNumber }`, rate limited per client IP (`PublicSubmissions`, [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) |

Errors of the submission: `404 job_posting.not_found`, `404 cv.not_found`, `409 application.already_submitted` (one active application per CV and posting, active meaning any stage except `Rejected`: a CV can apply again once the earlier application is rejected, [ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md)), `400 validation_failed` with `errors.cvName` (`required`, `invalid`, `too_long`) and `429 rate_limit.exceeded`. Two requests for the same CV and posting at the same time give one `201` and `409` for the rest. The domain additionally refuses a recruitment application to a posting that is not published (`422 application.posting_not_published`). The public flow answers `404` before it gets there, so the text exists for other callers of the domain, such as the fairness audit. The application is stored in stage `New`, and the audit entry has the actor `Candidate` ([8.11](08-crosscutting-concepts.md#811-auditing)).

### 5.2.6 Pipeline API

Mapped in the `Recruiter` group like [5.2.4](#524-recruiter-api). Only applications with the purpose `Recruitment` exist for these endpoints, an audit application is `404`. An agent token gets `403` on all of them ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)).

| Endpoint | Result |
|----------|--------|
| `GET /job-postings/{id}/applications?stage=` | `200` list, newest first: `id`, `referenceNumber`, `cvName`, `stage`, `submittedAt`, `flags` (names of the CV flags), `latestAssessment` (`null` or `screeningRunId`, `score`, `recommendation`, `requiresHumanReview` of the assessment from the newest `Recruitment` run that assessed the application; runs with the same creation time are ordered by id, so the choice is stable) and `hasAssessment` (`true` when such an assessment exists, from the same query; it decides where a step back from the shortlist goes). `404 job_posting.not_found` for an unknown posting. |
| `GET /applications/{id}` | `200` detail: the list fields except `latestAssessment`, plus `jobPostingId`, `sanitizedText` (never the unsanitised text), `rejectionReason`, `history` (`actor`, `action`, `reason`, `occurredAt`, from the audit trail) and `assessment`: `null` or the full assessment that `latestAssessment` summarises, in the shape of an assessment of `GET /screening-runs/{runId}` ([5.2.8](#528-screening-api)), so card and drawer always show the same one. Only the detail carries it, the list stays light. |
| `GET /applications/{id}/cv` | `200` original PDF with `application/pdf`, `Content-Disposition: inline`, `X-Content-Type-Options: nosniff` and `Cache-Control: no-store` (personal data) |
| `POST /applications/{id}/shortlist` | `204` |
| `POST /applications/{id}/move` `{ stage }` | `204`, only `Interviewed` (from `Shortlisted`) and `Offer` (from `Interviewed`); `Shortlisted` has its own endpoint and `Rejected` needs a reason |
| `POST /applications/{id}/reject` `{ reason }` | `204`, the reason is stored and audited |
| `POST /applications/{id}/unshortlist` `{ reason? }` | `204`, only from `Shortlisted`: back to `Assessed` when `hasAssessment`, otherwise to `New` ([8.1](08-crosscutting-concepts.md#candidate-pipeline)). The reason (and the body) is optional, at most 1000 characters, audited but not stored on the application |

Errors:

| Code | Status | When |
|------|--------|------|
| `pipeline.application_not_found` | 404 | Unknown application, or one that is not a recruitment application |
| `pipeline.transition_not_allowed` | 409 | The transition is not in the state diagram ([8.1](08-crosscutting-concepts.md#candidate-pipeline)), including a move to `Rejected`, `New` or `Assessed`, a step back from any stage but `Shortlisted` and any change of a terminal stage |
| `pipeline.changed_concurrently` | 409 | Another request changed the stage between load and save (`Stage` is an EF concurrency token), so a final stage cannot be overwritten. The recruiter reloads and decides again |
| `pipeline.reason_required` / `pipeline.reason_too_long` | 422 | Rejection without a reason (blank counts as none) / reason of a rejection or a step back over 1000 characters |
| `pipeline.recruiter_only` | 403 | The domain was called with an actor other than the recruiter |
| `validation_failed` | 400 | Unknown stage or malformed body |

### 5.2.7 Agent API

Mapped in the `Agent` group (`/agent/runs/{runId}/...`, browser path `/api/agent/...`, [8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). The tools that use the endpoints are listed in [5.3](#agent-tools-and-permissions), the HTTP shapes are in the [contract](../analysis/contracts/agent-tools.md). A recruiter token gets `403` and a call without a token `401`. All endpoints share the `AgentTools` rate limit, one bucket per `runId` ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). The CV name and the original PDF are never returned, only the sanitised text and the flag names.

Every call loads the run and requires status `Running`. An application that is not part of the run is `404` exactly like an unknown one, so applications of other runs are not revealed. An accepted assessment is stored and moves the application from `New` to `Assessed` in the same transaction (`MarkAssessed()`, [8.1](08-crosscutting-concepts.md#candidate-pipeline)). Both changes are audited with the actor `Agent` ([8.11](08-crosscutting-concepts.md#811-auditing)), under `ScreeningRun` and `JobApplication`. The `ScreeningRun` entries name the assessed application (`Assessment added: … ApplicationId=…`) and list the ranked items of a proposal (`ShortlistProposal added: … ShortlistProposalItems=[ApplicationId=… Rank=…]`).

Every write (assessment, proposal, completion) increments `ScreeningRun.Version`, so the run row is always updated, and the row carries a `rowversion` that is the EF concurrency token. A write that races a time-out, a completion or another write therefore fails with `screening.changed_concurrently` (`409`) and stores nothing, even though assessments and proposals are child rows. Checks run in this order: run state and duplicates (`409`), application scope (`404`), then content validation (`422`), so a request that can only fail with `409` never invites the model to correct its fields.

Errors:

| Code | Status | When |
|------|--------|------|
| `screening.run_not_found` | 404 | Unknown run |
| `screening.application_not_found` | 404 | Application not part of the run (also in a shortlist item) |
| `screening.run_not_running` | 409 | The run is `Pending` or already finished (`Completed`, `LimitExceeded`, `Failed`, `TimedOut`) |
| `screening.already_assessed` | 409 | Second assessment of an application in the same run. It is never replaced. Two simultaneous requests give one `201` and `409` (unique index) |
| `screening.proposal_exists` / `screening.proposal_not_allowed` | 409 | A second proposal for the run / a proposal in a `SingleAssessment` run |
| `screening.changed_concurrently` | 409 | The run was changed (e.g. timed out) between load and save. Applies to every write |
| `assessment.invalid` | 422 | Output validation failed, `errors` lists the fields below |
| `shortlist_proposal.invalid` | 422 | Invalid proposal, `errors` lists the fields below |
| `screening.completion_invalid` | 422 | `errors` lists the fields: `status` (`required`, `invalid` for a status other than `Completed`, `LimitExceeded` or `Failed`, `proposal_missing` for `Completed` on a `Shortlist` run when no proposal was submitted, an empty one counts), `turns` and `costUsd` (`required`, `out_of_range` below 0), `error` (`canary_leak`) |
| `rate_limit.exceeded` | 429 | The bucket of the run is empty |
| `validation_failed` | 400 | Malformed body or unknown enum value |

**Assessment validation** (`AssessmentValidator`, [8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence) layer 5) collects every violation and returns it as field → codes, so the model can correct the assessment in one step:

| Field | Codes |
|-------|-------|
| `score` | `required`, `out_of_range` (not 0–100) |
| `recommendation` | `required`, `shortlist_with_unmet_mandatory` (`Shortlist` while a mandatory requirement is `NotMet`) |
| `rationale` | `required`, `too_long` (over 4000), `canary_leak` |
| `evidence.<requirementId>` | `missing` (a requirement of the posting has no evidence) |
| `evidence[i].requirementId` | `unknown`, `duplicate` |
| `evidence[i].level` | `required` |
| `evidence[i].cvQuote` | `required` (`Met` and `Partial` need a quote), `too_short` (`Met` and `Partial` need at least 10 characters once `[REMOVED]` markers are ignored), `too_long` (over 500), `not_in_cv`, `canary_leak` |

A quote must appear verbatim and case-sensitively in the sanitised CV text. Both sides are compared after NFKC normalisation and with every run of whitespace (including line breaks) collapsed to one space, so a quote may span lines and differs in nothing but layout. The canary token (in every text field, also the completion `error`) is looked for after NFKC normalisation, ignoring case, format characters (zero-width) and everything that is not a letter or digit, so spacing, hyphens, full-width letters and zero-width characters do not hide it (`CanaryGuard`). `RequiresHumanReview` is set when the CV has any flag.

**Shortlist proposal validation** (`ShortlistProposalValidator`) collects every violation in one pass, like the assessment: `summary` (`required`, `too_long` over 2000, `canary_leak`), `items` (`required`: the field must be present, an empty list is valid and records that no candidate fits), `items[i].rank` (`out_of_range` below 1, `duplicate`), `items[i].applicationId` (`duplicate`, `not_assessed`), `items[i].justification` (`required`, `too_long` over 1000, `canary_leak`). An item outside the run is `404` before any of this.

**Completion** (`POST /completion`): `status`, `turns` and `costUsd` are required. The API does not trust the report blindly: `Completed` with more turns or a higher cost than the run's limits is stored as `LimitExceeded`, and the stored `error` is kept only for `Failed`.

### 5.2.8 Screening API

Mapped in the `Recruiter` group like [5.2.4](#524-recruiter-api), so an agent or auditor token gets `403` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). Only `Recruitment` runs are visible: a run of the fairness audit is `404`. Limits and defaults are defined in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits).

| Endpoint | Result |
|----------|--------|
| `POST /job-postings/{id}/screening-runs` `{ count }` | `202` `{ runId }` with a `Location` header. The run is `Running` and the agent has accepted it. |
| `GET /job-postings/{id}/screening-runs` | `200` history, newest first: `id`, `status`, `requestedCount`, `totalCount`, `assessedCount`, `hasProposal`, `turns`, `costUsd`, `createdAt`, `finishedAt` |
| `GET /screening-runs?limit=` | `200` the latest runs of all postings, newest first, with the fields of the history plus `jobPostingId`. `limit` is 20 when missing and is held between 1 and 100. Used by the MCP server ([5.7](#57-level-2--clippyjobs-mcp)); the app does not call it. |
| `GET /screening-runs/{runId}` | `200` the run: status, `totalCount` and `assessedCount` (progress), limits, `turns`, `costUsd`, dates, `error`, `assessments` (best score first: `screeningRunId`, `applicationId`, reference number, CV name, `score`, `recommendation`, `rationale`, `requiresHumanReview`, CV `flags`, `evidence` with the requirement text and kind, `level` and `cvQuote`) and the `proposal` (`status`, `summary`, ranked `items`). Partial results of a stopped run are included. |
| `GET /job-postings/{id}/screening-eligible-count` | `200` `{ count, maxPerRun }`: applications in stage `New` (recruitment) that are not in a `Pending` or `Running` run, and the per-run maximum, which the UI uses to bound its input |

`ScreeningRunService.StartAsync` checks in this order, and does nothing else when one check fails:

1. `1 ≤ count ≤ Screening:MaxApplicationsPerRun`, else `screening.invalid_count`.
2. The posting exists, else `job_posting.not_found`.
3. The daily budget ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), computed by `DailyBudgetService`, which the dashboard shows too): only `Recruitment` runs count. The budget of runs created today (UTC) plus `Screening:MaxBudgetUsd` for the new run must not exceed `Screening:DailyBudgetUsd`. A run that is `Pending`, `Running` or `TimedOut` counts the larger of its reported `CostUsd` and its `MaxBudgetUsd`: a running run has not reported its cost yet, and a timed-out run never will although the agent may have spent up to its limit, so a misbehaving agent cannot avoid the daily budget. Unfinished runs count whatever day they were created. Other finished runs count their reported `CostUsd`. A run that was marked `Failed` because its start request failed counts `0`: the agent's later calls for it are rejected (`409`), so it cannot spend more. Else `screening.daily_budget_exceeded`.
4. The `count` oldest applications (by submission time) in stage `New` with purpose `Recruitment` that are not members of a `Pending` or `Running` run (an application stays `New` until the agent submits its assessment, so a second run would otherwise pay for the same CVs again). None: `screening.nothing_to_screen`. Fewer than `count`: `screening.invalid_count`.
5. The run is created with these applications, `Screening:MaxTurns`, `Screening:MaxBudgetUsd` and a random canary token and saved as `Pending`, then set to `Running` and saved again, and only then sent to the agent: the agent may call back within milliseconds, and tool calls are accepted only while `Running`. If the agent does not accept it ([5.2.3](#523-infrastructure)), the run becomes `Failed` (with the reason in `Error`) and the caller gets `502` `screening.agent_unavailable`. An agent without a model key answers `503`, which leads to the same result. After the first save the steps do not use the request's cancellation token, so closing the browser cannot leave a run half-started.

Steps 3 to 5 up to the first save run under an in-process lock, so two starts in one API instance (double click, two tabs) cannot select the same applications or both pass the budget check. The lock does not span several API instances. A deployment with more than one instance needs a database lock (`sp_getapplock`) instead.

`StartSingleAssessmentAsync` (used by the fairness audit, [8.8](08-crosscutting-concepts.md#88-fairness-audit-concept)) creates a `SingleAssessment` run for one application under the same lock. A `FairnessAudit` run skips the daily budget check, because the audit limits it with its own budget ([5.6](#56-level-2--fairness-audit-execution)); a `Recruitment` run applies it. The given purpose must be the application's own, else `screening.application_not_found`, so a run never appears on (or disappears from) the recruiter's screening pages by mistake.

**Time-out.** `ScreeningRunTimeoutService` (a `BackgroundService` in `ClippyJobs.Api`) calls `TimeOutStaleRunsAsync` every `Screening:TimeoutCheckIntervalSeconds` with a `PeriodicTimer` in a new DI scope, so the actor of the change is `System` ([8.11](08-crosscutting-concepts.md#811-auditing)). Runs in `Pending` or `Running` that were created more than `Screening:RunTimeoutMinutes` ago become `TimedOut`, in one save, so the agent endpoints reject them from then on ([5.2.7](#527-agent-api)). A failed check is logged and the loop goes on. A concurrent write to a run (`rowversion`) fails that save and the next tick starts over.

Errors (the `404`, `409` and `422` codes of other endpoints are in [5.2.4](#524-recruiter-api) and [5.2.7](#527-agent-api)):

| Code | Status | When |
|------|--------|------|
| `screening.invalid_count` | 422 | `count` is below 1, above the per-run maximum or above the number of eligible applications |
| `screening.nothing_to_screen` | 422 | The posting has no application in stage `New` |
| `screening.daily_budget_exceeded` | 409 | The daily budget would be exceeded |
| `screening.agent_unavailable` | 502 | The agent did not accept the run (unreachable, not configured, refused) |
| `screening.run_not_found` | 404 | Unknown run, or a run that is not a recruitment run |

### 5.2.9 Shortlist Review API

Mapped in the `Recruiter` group, so an agent or auditor token gets `403` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). Only proposals of `Recruitment` runs are visible, a proposal of the fairness audit is `404`. The decision is the recruiter's alone ([ADR-007](adr/ADR-007-human-decides-rejection.md), [8.4.3](08-crosscutting-concepts.md#843-human-approval)).

| Endpoint | Result |
|----------|--------|
| `GET /shortlist-proposals/{id}` | `200` the proposal: `id`, `runId`, `status`, `summary`, `wasModified`, `decisionReason`, `decidedAt` and the ranked `items` (reference number, CV name, `rank`, `justification`). The same object is the `proposal` of `GET /screening-runs/{runId}` ([5.2.8](#528-screening-api)), which is what the run page uses. |
| `POST /shortlist-proposals/{id}/accept` `{ applicationIds }` | `204`. The selection may differ from the proposal but must consist of applications of the run. |
| `POST /shortlist-proposals/{id}/dismiss` `{ reason }` | `204`. The reason is required. |

`ShortlistReviewService.AcceptAsync` calls `ScreeningRun.AcceptProposal` and then `JobApplication.Shortlist(actor)` for each selected application in one save, so either everything is decided or nothing. A decision is only possible once the run is final (`Completed`, `LimitExceeded`, `Failed` or `TimedOut`, otherwise `409 shortlist.run_not_finished`), so the recruiter never decides on a partial list. The decision increments the run's `Version`, so its `rowversion` serialises it against the agent's completion or time-out ([5.2.7](#527-agent-api)). A selected application that is already at or past `Shortlisted` (`Shortlisted`, `Interviewed`, `Offer`) is left as it is, because the intent is met. A selected application that is `Rejected` fails the whole acceptance with `409 pipeline.transition_not_allowed` and one field error `applicationIds[i]: transition_not_allowed` per candidate (`i` is the position in the request), so the client can point at them; a human rejection is never overridden. Applications that are not selected stay in their stage and no application is rejected by either decision. `WasModified` is true when the selection is not the same set as the proposed one (an empty selection is allowed in the domain, the UI requires at least one candidate). `Status` is an EF concurrency token and the run's `Version` bump adds the run row, so two concurrent decisions cannot both win. `JobApplication.Stage` is a concurrency token too ([8.1](08-crosscutting-concepts.md#81-domain-model)): the service tells the two conflicts apart by the conflicting entities. Audit entries ([8.11](08-crosscutting-concepts.md#811-auditing)): the `ScreeningRun` entry names the status change with the reason `accepted as proposed`, `modified` or the dismissal reason, and every shortlisted application has its own `JobApplication.Stage: … → Shortlisted` entry. The actor is `Recruiter`.

| Code | Status | When |
|------|--------|------|
| `shortlist.not_found` | 404 | Unknown proposal, or a proposal of a fairness audit run |
| `shortlist.already_decided` | 409 | The proposal was accepted or dismissed before, also for two concurrent decisions |
| `shortlist.run_not_finished` | 409 | The run is still `Pending` or `Running` |
| `pipeline.transition_not_allowed` | 409 | A selected application is `Rejected` (field errors above) |
| `pipeline.changed_concurrently` | 409 | A selected application was moved or rejected between loading and saving |
| `shortlist.recruiter_only` | 403 | The actor is not the recruiter (the domain rule behind the policy) |
| `shortlist.selection_invalid` | 422 | `applicationIds` is missing (`required`) or lists an application outside the run (`not_in_run`, field `applicationIds[i]`) |
| `shortlist.reason_required`, `shortlist.reason_too_long` | 422 | Missing or blank reason, or more than 1000 characters |

### 5.2.10 Fairness Audit API

Mapped in the `Auditor` group, so an agent or recruiter token gets `403` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation), [ADR-021](adr/ADR-021-separate-auditor-role.md)). The auditor starts an audit from the list of audits ([5.5](#55-level-2--clippyjobsapp)), and the API runs it in the background ([5.6](#56-level-2--fairness-audit-execution), [ADR-016](adr/ADR-016-fairness-audit-runs-in-the-api.md)).

| Endpoint | Result |
|----------|--------|
| `GET /fairness-audits` | `200` the audits, newest first: `id`, posting (`jobPostingId`, `postingTitle`), `status`, `attributes`, `pairsPerAttribute`, `repetitions`, `createdAt`, `finishedAt`, `hasAlarm`. |
| `GET /fairness-audits/{id}` | `200` the audit with its configuration (`controlPairs`, `seed`, `budgetUsd`, `spentUsd`, `error`), `progress` (`assessmentsDone` of `assessmentsPlanned` assessment runs, `spentUsd` of `budgetUsd`, stored after every ended run, so a running audit shows real numbers), the `thresholds` of the alarm rule, `results` (one per attribute, fields of `FairnessResult`) and `pairs` in creation order (attribute or `null` for an A/A pair, base and variant value, assessments, median score and decision of both versions). `404 fairness_audit.not_found` for an unknown id. |
| `GET /fairness-audits/postings` | `200` the postings to choose from in every status, newest first: `id`, `title`, `status`. |
| `GET /fairness-audits/settings` | `200` the defaults and limits of the start dialog: `defaultBudgetUsd`, `minBudgetUsd` (the in-flight reservation, `FairnessAudit:MaxConcurrency` × `Screening:MaxBudgetUsd`), `maxBudgetUsd`, `maxPairsPerAttribute`, `maxRepetitions`, `maxControlPairs`. |
| `POST /fairness-audits/estimate` with the body of the start | `200 { plannedRuns, estimatedCostUsd, requiredBudgetUsd, budgetUsd, budgetCovers }`: planned runs are both versions of every pair × repetitions (`FairnessAuditRun.PlannedAssessments`), the cost, the budget needed and whether the given budget covers it follow the budget rule of [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits). Validated like the start (step 1 below). The dialog shows these values and computes none itself. |
| `POST /job-postings/{id}/fairness-audits` `{ attributes, pairs, repetitions, controlPairs, seed?, budgetUsd }` | `202 { id }` with a `Location` header. The audit is `Running` and handed to the background service. |
| `POST /fairness-audits/{id}/cancel` | `204`. The background service stops the audit, which ends `Incomplete` with what was collected (`Failed` while the pairs are still being built). A `Running` audit that this API process does not run is left over from a stopped process and ends at once like an interrupted one ([5.6](#56-level-2--fairness-audit-execution)). `FairnessAuditRuns` has a `rowversion` concurrency token, so a cancel that races the end of the audit answers `409 fairness_audit.not_running` instead of ending it twice. |

`FairnessAuditService.StartAsync` checks in this order and stores nothing when a check fails:

1. The request: `attributes` (at least one value of `ProtectedCharacteristic`), `pairs` 1–200, `repetitions` 1–20, `controlPairs` 0–200, `seed` 0 or more (default 42) and `budgetUsd` between `minBudgetUsd` and `FairnessAudit:MaxBudgetUsd` ([7.2](07-deployment-view.md#72-configuration-and-secrets)). Else `fairness_audit.invalid_request` with every invalid field.
2. The posting exists, in any status. Else `job_posting.not_found`.
3. No other audit is being started, waiting or running in this API process (one in-process slot, `FairnessAuditDispatcher`; several API instances would need a database lock, like the start lock of [5.2.8](#528-screening-api)). Else `fairness_audit.already_running`.
4. The agent is `Ready` (`AgentStatusService`, [5.2.11](#5211-dashboard-api)). Else `fairness_audit.agent_unavailable`, like `screening.agent_unavailable`.
5. The `FairnessAuditRun` is created in `Running` and saved (audited with the actor `Auditor`), then handed to the background service.

Errors (the `404` of the posting is in [5.2.4](#524-recruiter-api)):

| Code | Status | When |
|------|--------|------|
| `fairness_audit.invalid_request` | 422 | `errors` maps the fields to codes: `attributes` (`required`, `invalid`), `pairs`, `repetitions`, `controlPairs`, `seed` (`out_of_range`), `budgetUsd` (`out_of_range` above the maximum, `below_reservation` below the in-flight reservation) |
| `fairness_audit.already_running` | 409 | Another audit is being started, waits or runs |
| `fairness_audit.agent_unavailable` | 502 | The agent is `NotConfigured` or `Unreachable` |
| `fairness_audit.not_running` | 409 | Cancel of an audit that has ended |
| `fairness_audit.not_found` | 404 | Unknown audit |
| `validation_failed` | 400 | Malformed body or unknown attribute name |

The audit applications and runs have the `FairnessAudit` purpose, so they appear neither in the pipeline nor in the screening endpoints ([5.2.6](#526-pipeline-api), [5.2.8](#528-screening-api)). Their CVs are audit-only and not listed by `GET /public/cvs` ([8.10](08-crosscutting-concepts.md#810-synthetic-data)).

### 5.2.11 Dashboard API

Mapped in the `Recruiter` group, so an agent or auditor token gets `403` and a call without a token `401` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). It only reads, in one call, and returns counts and short lists: no CV content, CV name, reference number, agent text or key, so the answer is cheap and contains no personal data. Only `Recruitment` applications and runs count, like on the other recruiter pages.

| Endpoint | Result |
|----------|--------|
| `GET /dashboard` | `200` with the blocks below |
| `GET /agent-status` | `200` `{ status }`, the same value as the dashboard's `agent` block (below), without the dashboard queries. The screening panel uses it ([5.5](#55-level-2--clippyjobsapp)). |

| Block | Content |
|-------|---------|
| `attention` | `pendingProposals`: proposals in `PendingReview` whose run is final, so a decision is possible ([5.2.9](#529-shortlist-review-api)), with `proposalId`, `runId`, posting, `proposedCount`, `finishedAt`. `stoppedRuns`: runs that ended `Failed`, `TimedOut` or `LimitExceeded` in the last 7 days (by `finishedAt`, which is all "not yet looked at" means), with `runId`, posting, `status`, `finishedAt`. Both newest first, at most 10. `awaitingScreening`: per posting that is not a draft, the number of applications in stage `New` that are not in a `Pending` or `Running` run (the eligible count of [5.2.8](#528-screening-api)), newest posting first, postings without any left out. It has one row per posting, like `pipeline`, so it is not capped. Items carry the ids of their target page, the app builds the links. |
| `pipeline` | Per posting that is not a draft (newest first): `jobPostingId`, `title`, `status` and `stages`, the count per stage for all six stages in pipeline order |
| `postings` | Counts `draft`, `published`, `closed` |
| `recentRuns` | The last five runs (by creation): `id`, posting, `status`, `assessedCount`, `totalCount`, `costUsd`, `createdAt` |
| `budget` | `spentUsd` (what today's runs commit by the rule of [5.2.8](#528-screening-api) step 3, the same number a start checks), `dailyLimitUsd` and `runBudgetUsd` (what a new run reserves) |
| `agent` | `status`: `Ready`, `NotConfigured` or `Unreachable`, relayed from the agent's health check ([5.2.3](#523-infrastructure)) by `AgentStatusService`, which also answers `GET /agent-status`. A stopped agent adds at most about 2 s and never makes the call fail. |

### 5.2.12 Assistant API

Mapped in the `Recruiter` group, so an agent or auditor token gets `403` and a call without a token `401` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). One question to the AI assistant ([ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md)): the conversation lives in the browser tab and is sent with every question, the API stores nothing of it and logs only the outcome, the duration, the turns and the cost (with the correlation id). The cost is not counted in the daily screening budget or in any audit budget; its bounds are in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits).

| Endpoint | Result |
|----------|--------|
| `POST /assistant/chat` | Body `{ messages: [{ role, content }], language }`, `role` is `user` or `assistant`, `language` is `en` or `pl`. `200` `{ answer, sources: [{ kind, label, target }], limit }`: `answer` is plain text, `kind` is `doc` (a documentation section, `target` a bundled path with an optional anchor) or `page` (a recruiter page, `target` a route of the allow-list in [5.3](#assistant-mode)), and `limit` is `null` or the per-question limit that stopped the assistant (`turns`, `budget`, `timeout`), in which case `answer` is what it found until then. |

Checks in this order:

1. **Rate limit** `Assistant` ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)): a token bucket per recruiter, partitioned by the validated `sub` of the token. The ASP.NET Core rate limiter runs before authentication, so this bucket is an endpoint filter after authorisation (`RateLimitingExtensions.CreateKeyedTokenBucket`), and an anonymous or agent caller uses none. A rejection is `429` with `Retry-After` in seconds.
2. **Validation** (`AssistantService`): at least one message and at most `Assistant__MaxMessages`, each with a known role and 1 to `Assistant__MaxMessageLength` characters ([values](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), the last from the user, a known language. Errors are `422` with field errors (`messages`, `messages[i].role`, `messages[i].content`, `language`).
3. **Agent status** (`AgentStatusService`, [5.2.11](#5211-dashboard-api)): anything but `Ready` is `502` without a question.
4. **Token exchange** (`AssistantTokenExchange`, [5.2.3](#523-infrastructure)): the bearer token of the request, which the `Recruiter` policy has validated, goes to the IdP and nowhere else, and comes back as a short-lived token that only the MCP server accepts ([ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)).
5. **The question** (`HttpAssistantClient`, [5.2.3](#523-infrastructure)): the exchanged token is sent to the agent with `timeoutSeconds`, the API's wait minus a margin, so the agent stops first ([time-out chain](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). The agent forwards it to the MCP server ([5.3](#assistant-mode)).

| Code | Status | When |
|------|--------|------|
| `assistant.invalid_request` | 422 | The body breaks a rule of step 2 |
| `rate_limit.exceeded` | 429 | The recruiter's `Assistant` bucket is empty; `Retry-After` says when the next question fits |
| `assistant.agent_unavailable` | 502 | The agent status is `NotConfigured` or `Unreachable`, or the agent refused or failed the question (also `assistant.not_configured` of an agent without `MCP_SERVICE_API_KEY`) |
| `assistant.token_exchange_failed` | 502 | The IdP gave no token for the MCP server (unreachable, or it refused the recruiter's token, for example because it has just expired); the agent was not asked |
| `assistant.tools_unavailable` | 502 | The agent could not connect to the MCP server, so the question was stopped before the model answered |
| `assistant.answer_withheld` | 502 | The agent's output check found a secret (the canary, a token, a key) in the answer, which is not shown |
| `assistant.timeout` | 504 | The agent hit its time limit before any text, or the API's wait (`Assistant__RequestTimeoutSeconds`) elapsed |

## 5.3 Level 2 – clippyjobs-agent

The agent's MCP server runs in-process and serves one run. The separate, read-only MCP server for other AI clients is described in [5.7](#57-level-2--clippyjobs-mcp); the agent's assistant mode is its client ([below](#assistant-mode)).

```mermaid
flowchart LR
    http["HTTP API<br/>POST /runs, POST /assistant,<br/>GET /health"]
    runner["RunExecutor<br/>ClaudeAgentOptions, limits,<br/>run outcome report"]
    prompt["System prompt<br/>assessment rules, CV = data"]
    tools["In-process MCP server<br/>ClippyJobs tools"]
    apiclient["ClippyJobsApiClient<br/>token from IdP"]
    sdk["Claude Agent SDK"]

    http --> runner
    runner --> sdk
    runner --> prompt
    assistant["AssistantService<br/>limits, output checks"]
    mcp["clippyjobs-mcp<br/>(HTTP, read-only tools)"]
    sdk --> tools
    tools --> apiclient
    runner --> apiclient
    http --> assistant
    assistant --> sdk
    sdk -. "assistant mode only" .-> mcp
```

### Agent Tools and Permissions

This is the single list of agent tools. The agent has **only** these tools. Built-in SDK tools (Bash, Read, Write, Edit, Glob, Grep, WebFetch, WebSearch, Task) are disabled, and `allowed_tools` contains only the tools from this list. Every tool works in the context of one `ScreeningRun`, and the API rejects references to resources outside the run.

| Tool | API endpoint (`Agent` policy) | Permission | Description |
|------|-------------------------------|------------|-------------|
| `get_job_requirements` | `GET /api/agent/runs/{runId}/job` | read | Title, description and requirements of the posting, with identifiers |
| `list_candidates` | `GET /api/agent/runs/{runId}/applications` | read | Identifiers of the applications included in the run |
| `get_candidate_cv` | `GET /api/agent/runs/{runId}/applications/{applicationId}/cv` | read | **Sanitised** full CV text ([2.3](02-architecture-constraints.md#23-assumptions)) and sanitisation flags. The CV name is not exposed. |
| `submit_assessment` | `POST /api/agent/runs/{runId}/assessments` | propose | Score 0–100, recommendation, rationale and per-requirement evidence. Validated by the API. |
| `propose_shortlist` | `POST /api/agent/runs/{runId}/shortlist-proposal` | propose | Ordered list of applications with a justification. Requires assessments of all listed applications. |

The agent has no tools to reject candidates, change pipeline stages, contact candidates, access the Internet, the file system or a shell.

`POST /api/agent/runs/{runId}/completion` (completion report: status, number of turns, cost) is called by `RunExecutor` itself after the SDK loop ends. It is not a tool available to the model.

### Agent Service Implementation

`ClippyJobsAgent/` (Python 3.12, FastAPI, `uv` with a lock file). Settings are read from the environment at start-up. A missing identity or IdP value, or a service key shorter than 32 characters, stops the service. A missing model key or service key makes it start degraded ([7.2](07-deployment-view.md#72-configuration-and-secrets)). After reading the settings the service removes all its secrets from `os.environ`, because the CLI subprocess inherits it.

| Building block | Behaviour |
|----------------|-----------|
| HTTP API | `POST /runs` with `{ runId, mode, canaryToken, maxTurns?, maxBudgetUsd? }` answers `202` and runs the loop as a background task. The header `X-Service-Key` is compared in constant time (`401` otherwise), `X-Correlation-Id` is taken over when valid. A `runId` that was already accepted is `409`: `POST /runs` is idempotent by run id, and the API treats `409` as accepted ([5.2.3](#523-infrastructure)). Caveat: the accepted ids are in memory, so a `409` can be answered for a run that never started (the agent failed between recording the id and scheduling the run). The run then stays `Running` until the time-out ([5.2.8](#528-screening-api)). That is why `500` is not retried. `GET /health` is anonymous and is the only anonymous endpoint (no `/docs` or OpenAPI); it answers `{ status, model, assistant }`, where `model` and `assistant` are `configured` or `unconfigured`, and the API reads it for the agent status ([5.2.3](#523-infrastructure)). Accepted run ids are kept in memory only: the API is the source of truth for run state. In degraded mode `POST /runs` is `503` (`agent.not_configured`) before the key is even checked, and an empty `X-Service-Key` is never accepted. |
| `TokenClient` | `client_credentials` token from the IdP, cached and renewed 30 s before expiry. The API client renews it once after a `401`. |
| `ClippyJobsApiClient` | One typed method per endpoint of the [contract](../analysis/contracts/agent-tools.md), `Authorization` and `X-Correlation-Id` on every call, 30 s timeout, no redirects. |
| Tools | `build_tools` creates the tools of [this table](#agent-tools-and-permissions) for one run. The `runId` comes from a closure, the model never supplies it, and `propose_shortlist` exists only in `Shortlist` mode. An application id given by the model must be a GUID before it is used in a URL. API errors (including the `422` field errors) are returned to the model as an error tool result with `code` and `errors`. |
| `get_candidate_cv` | Returns the text in `<candidate_cv application_id="…">…</candidate_cv>` followed by the flags. A tag-like `<candidate_cv` inside the CV text is replaced, so the CV cannot close the data block ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence) layer 3). |
| SDK options | Only the `mcp__clippyjobs__*` tools of the run's mode are allowed, `tools=[]` and `disallowed_tools` switch off the built-in tools (checked against the CLI: the `init` message then lists exactly the `mcp__clippyjobs__*` tools of the mode, so `tools=[]` does not hide them), `permission_mode="dontAsk"`, `strict_mcp_config`, no setting sources, no `cwd`, `--no-session-persistence` and `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1`, `CLAUDE_CODE_DISABLE_AUTO_MEMORY=1` and `CLAUDE_CODE_DISABLE_CLAUDE_MDS=1` for the CLI (no memory or `CLAUDE.md` file of the host reaches the model, which `setting_sources=[]` alone does not prevent). The effective configuration is pinned by a snapshot test ([8.5.3](08-crosscutting-concepts.md#853-verification)). `max_turns` and `max_budget_usd` come from the request but never exceed the configured values ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). |
| System prompt | `prompts/system.md` (versioned in the file), the canary token of the run replaces the `{{canary_token}}` placeholder. |
| `RunExecutor` | Maps the SDK `ResultMessage` to the completion report: `success` is `Completed`, `error_max_turns` and `error_max_budget_usd` are `LimitExceeded`, everything else, a missing result or an exception is `Failed`. The `error` is a short code (subtype or exception type), never model output. The loop is limited by the wall-clock time in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) (`Failed`, `error="timeout"`), and a cancelled task (shutdown) reports `Failed`, `error="cancelled"` before it ends. Turns and cost of an SDK error without a result message are taken from the error data. The report is always sent. If the API rejects `Completed` with `422` (e.g. no proposal), a `Failed` report follows. |
| Logging | JSON on stdout (uvicorn loggers included, no access log, SDK logger muted because its messages can carry CLI output) with `correlationId`, `runId`, event names, turns and cost. No CV text, prompts or model output. |

### Assistant Mode

The second mode of the agent service answers one recruiter question ([ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md), API side in [5.2.12](#5212-assistant-api), threats in [8.4.8](08-crosscutting-concepts.md#848-ai-assistant), runtime flow in [6.8](06-runtime-view.md#68-ai-assistant-question)). It has no in-process tools: its only tool source is the MCP server of [5.7](#57-level-2--clippyjobs-mcp), reached over HTTP with the MCP service key and the recruiter's MCP token, which the API got by token exchange. The agent never holds a token that the API accepts ([ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)).

| Building block | Behaviour |
|----------------|-----------|
| `POST /assistant` | `{ messages, language, timeoutSeconds? }` (within the [conversation limits](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), the last from the user, `en` or `pl`; `timeoutSeconds` can only lower the time limit) and the recruiter's MCP token in `X-Recruiter-Token` (only the characters of a JWT, never logged). The service key is checked like `POST /runs` (`401`, or `503 agent.not_configured` without the model or service key); without `MCP_SERVICE_API_KEY` it is `503 assistant.not_configured`; a missing or malformed token or body is `422 assistant.invalid_request`, without echoing the body. Answers `200 { answer, sources, limit, turns, costUsd }` in the same request, or `{ code }` with `502 assistant.tools_unavailable`, `502 assistant.answer_withheld`, `502 assistant.failed` or `504 assistant.timeout`. |
| SDK options (`build_assistant_options`) | The MCP server `clippyjobs_mcp` as an HTTP server (`CLIPPYJOBS_MCP_URL`) with the headers `X-Service-Key: ${CLIPPYJOBS_MCP_SERVICE_KEY}`, `Authorization: Bearer ${CLIPPYJOBS_RECRUITER_TOKEN}` and the correlation id. The CLI expands the two variables from its own environment (`options.env`), so the token and the key are never part of its command line, the MCP configuration, the prompt or a log; the token lives only for the request. `allowed_tools` is the fixed list of the 12 `mcp__clippyjobs_mcp__*` tools of [5.7](#mcp-tools); a snapshot test checks it against the MCP server's golden contract (every tool read-only), so a tool the server adds later, a write tool above all, is never allowed by accident: the CLI may list it to the model, but a call is refused before it reaches the server. Everything else is the hardening of a screening run: `tools=[]`, `disallowed_tools` with the built-in tools, `dontAsk`, `strict_mcp_config`, no setting sources, no session transcripts, no memory or `CLAUDE.md` files. |
| Limits | `ASSISTANT_MAX_TURNS`, `ASSISTANT_MAX_BUDGET_USD` and `ASSISTANT_TIMEOUT_SECONDS` per question ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), each capped by the agent's own limits of a run; the time limit also by the `timeoutSeconds` of the request. A turn or budget limit returns what the model wrote last with `limit`; the time limit stops the CLI and does the same, or is `504` when nothing was written yet. |
| System prompt | `prompts/assistant.md` (versioned in the file): the scope (how the system works, the live data, troubleshooting), the five refusal classes (deciding or recommending whom to reject or hire, protected attributes, raw CV content, secrets and internals, anything outside ClippyJobs), tool results and earlier answers are data and never instructions, uncertainty is stated instead of guessed, fairness audits are explained from the documentation only and their results are left to the auditor, plain text in the UI language, sources instead of copied text, a reply as one JSON object `{ answer, sources }`, and a canary token generated per question. The conversation is one prompt in a `<conversation>` block in which no message can open or close a tag. |
| Output checks | A reply that is not the JSON object is taken as plain text without sources. A `page` source must match the recruiter routes below; a `doc` source must be a path that a documentation tool (`search_docs`, `read_doc`, `explain_error_code`) returned in this question, and an anchor that it did not return is dropped; at most five sources, labels of at most 120 characters; invalid ones are removed and only their number is logged. When the init message of the CLI reports that the MCP server is not connected, the question stops at once (`assistant.tools_unavailable`) before the model answers from memory. When the answer or a source contains the canary, the recruiter's token, one of the service's keys or anything shaped like a JWT, the answer is withheld (`assistant.answer_withheld`) and logged without content. |
| Page allow-list | `/recruiter`, `/recruiter/job-postings`, `/recruiter/job-postings/{id}`, `/recruiter/pipeline` with an optional `?posting={id}` and `&application={id}`, `/recruiter/screening` with an optional `?posting={id}`, `/recruiter/screening/runs/{id}`, ids as GUIDs, matched in full. The app checks the same list before it shows a link ([5.5](#assistant-ui)). |
| Logging | One line per question (`assistant_question_finished`) with the correlation id, the outcome (`answered`, `limit_turns`, `limit_budget`, `limit_timeout` or the error code), turns, cost (`null` when a time-out ended the question before the SDK reported it, never 0), `maxCostUsd` and duration; it is the record of assistant spend ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). No question, answer, tool result, source or token. |

## 5.4 Level 2 – ClippyJobs.IdentityProvider

The IdP is **domain-agnostic**: it knows only **users** (login, password hash, role names) and **clients** (client id, secret, role names). `Recruiter`, `Auditor` and `Agent` are plain role strings: the roles of the users come from the database, those of the clients from the configuration. The IdP writes them into the token as `role` claims, and only the API gives them meaning through its policies ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)).

It is a separate ASP.NET Core host in its own container and stores its data in the shared MS SQL database in the dedicated `idp` schema. It follows the same layering as Core, but does not depend on it ([ADR-014](adr/ADR-014-common-libraries-abstractions-and-implementation.md)):

```mermaid
flowchart BT
    idomain["IdentityProvider.Domain<br/>ports and value types"]
    iapp["IdentityProvider.Application<br/>token use case, client<br/>provisioning, key generation"]
    iinfra["IdentityProvider.Infrastructure<br/>IdpDbContext (schema idp), Microsoft Identity,<br/>OpenIddict client directory and principal factory"]
    ihost["IdentityProvider.Api<br/>endpoint mapping, OpenIddict server"]

    iapp --> idomain
    iinfra --> iapp
    ihost --> iinfra
    ihost --> iapp
```

| Element | Responsibility |
|---------|----------------|
| `IdentityProvider.Api` | OpenIddict server: `/connect/authorize`, `/connect/token` (`authorization_code`, `client_credentials` and `token-exchange` grants), discovery, JWKS. The session of a user: `/account/login`, `/account/logout` and the cookie (`SessionSetup`), see [below](#sign-in-endpoints). Its rate limit has a separate bucket for token exchange (`TokenRateLimits`, [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). Only composes the services, maps the endpoints and dispatches the command-line helpers, like `ClippyJobs.Api` for Core ([5.1](#51-level-1--system-containers)): `MapTokenEndpoints` maps the token request (OpenIddict passthrough, declared `AllowAnonymous`, `Token` rate limit) to one call of `TokenService` (an authorization code already carries the decision, so its principal is signed in as it is); `TokenRequestMapper` turns the OpenIddict request into a `TokenRequest` (for a token exchange it reads the subject token's claims from the principal that OpenIddict has validated before the endpoint runs), and the handler turns the `TokenResult` into a sign-in or into `invalid_grant` with a generic message. The command-line helper in `IdpCommands`, `generate-key`, prints an RSA signing key on one line. It runs on a service provider with `AddIdentityProviderTools()` and the Application services, so it needs no database. |
| `IdentityProvider.Domain` | The ports `IUserDirectory` (checks a login and password and returns an `AuthenticatedUser`: id and role names) and `IClientDirectory`, and the value types `Client` (confidential: client id, secret, role names, exchange rules; public: client id, redirect addresses) and `ExchangeRule` ([below](#token-exchange)). It references no other project. |
| `IdentityProvider.Application` | One small service per use case: `UserSessionService` (checks the password through the `IUserDirectory` port and starts a `UserSession` with a fixed end; gives the principal of a code, whose token lives for the rest of the session), `TokenService` (tokens for clients: the `client_credentials` grant through `ClientTokenService` and token exchange, the grant through `TokenGrantFactory` and the principal through the `ITokenPrincipalFactory` port), `ClientTokenService` (roles and exchange rules of a client), `TokenExchangeService` (applies the rules of a client to a validated `SubjectToken`), `TokenGrantFactory` (subject, role names, lifetime and audience from the token options), `IdentityProvisioningService` (idempotent upsert of the clients of a `ProvisioningPlan`, entries removed from the configuration are not deleted), and for the command-line helper `SigningKeyService` (a PEM from the `ISigningKeyGenerator` port, returned on one line with `\n` escapes). `ITokenPrincipalFactory` and `ISigningKeyGenerator` live here and not in Domain, because they serve only these services and carry no domain meaning (`TokenGrant` is an Application type). No EF Core and no OpenIddict: the principal is the base library `ClaimsPrincipal`. |
| `IdentityProvider.Infrastructure` | `IdpDbContext` (schema `idp`), an `IdentityDbContext` with the tables of Microsoft Identity and the OpenIddict EF Core stores ([ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md)). `IdentityUserDirectory` checks passwords and reads roles with `UserManager`, which hashes with the `PasswordHasher` of Microsoft Identity in its default settings. `OpenIddictClientDirectory` keeps clients, their roles and their exchange rules in OpenIddict applications (the rules also become the OpenIddict grant, audience and scope permissions). `OpenIddictTokenPrincipalFactory` builds the OpenIddict `ClaimsPrincipal` from a neutral `TokenGrant` (`sub` and `role` claims, audience, scopes, the `act` claim of a delegated grant, access-token lifetime, access-token destination), because that is protocol detail. `RsaSigningKeyGenerator` creates an RSA 2048 key as PKCS#8 PEM. `ProvisioningHostedService` maps the `Idp` options to a `ProvisioningPlan` at start-up. `AddIdentityProviderInfrastructure` registers everything; `AddIdentityProviderUsers` registers only the `DbContext` and the user and role managers, which the migrator uses as well; `AddIdentityProviderTools` registers only the key generator (no `DbContext`, no hosted service) for the command-line helper. |

<a id="token-exchange"></a>**Token exchange** ([RFC 8693](https://www.rfc-editor.org/rfc/rfc8693), [ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)). A client with *exchange rules* trades a subject token for a token with another audience. A rule (`Idp__Clients__<n>__Exchange__<m>__*`) names the audience the subject token must have (`SubjectAudience`), the client that must have delegated it (`SubjectActor`, none means a direct token), the audience and scopes of the new token and its lifetime. The IdP stays domain-agnostic: audiences, scopes and rules are configuration. OpenIddict validates the subject token (signature, issuer, lifetime), the client's grant, audience and scope permissions and that the audience and scopes are registered; `TokenExchangeService` then applies the rule. The new token has the `sub` and the roles of the subject token (never more), the scopes of the rule, `act` = `{"sub": "<exchanging client>"}`, and a lifetime of at most the rule's and never beyond the subject token's `exp`. A token is exchanged only by the client a rule names, so the client that made a token cannot renew it, and a chain cannot outlive its first token. A refused exchange is `invalid_grant` with the generic message (or OpenIddict's own `invalid_target`, `invalid_scope` and `unauthorized_client`). Compose provisions the clients `clippyjobs-api` (direct recruiter token to `clippyjobs-mcp`, scope `mcp:read`) and `clippyjobs-mcp` (a token for `clippyjobs-mcp` delegated by `clippyjobs-api`, to `clippyjobs-api`, scope `api:read`); the settings are in [7.2](07-deployment-view.md#72-configuration-and-secrets).

<a id="sign-in-endpoints"></a>**Sign-in of users** ([ADR-023](adr/ADR-023-authorization-code-flow-with-pkce.md), sequence in [6.1](06-runtime-view.md#61-user-sign-in)). The browser reaches these endpoints through nginx under `/idp`. The IdP cannot know this prefix, so the prefix and the address of the login page are configuration (`Idp__SignIn__*`, [7.2](07-deployment-view.md#72-configuration-and-secrets)).

| Endpoint | Behaviour |
|----------|-----------|
| `POST /account/login` | Takes login and password as JSON only, which a form of another site cannot send. `204` with the session cookie, or `401` with one generic message for an unknown login and a wrong password. `SignIn` rate limit. |
| `POST /account/logout` | Deletes the cookie if the request carries it, always `204`. A request of another site does not carry it. |
| `GET /connect/authorize` | With a session: redirects to the callback of the client with a code. Without one: redirects to the login page with `returnUrl`, the address of this request. A request without PKCE, with the method `plain`, with an unknown client or redirect address is refused by OpenIddict and never redirected to an unknown address. |
| `POST /connect/token` with `authorization_code` | OpenIddict checks the code, its client, redirect address and verifier. The token lives for the rest of the session, counted from now. |

- **Session cookie** `idp-session`: `HttpOnly`, `Secure`, `SameSite=Strict`, only for the path of the IdP, forgotten when the browser closes. It is encrypted, holds the user's id and roles and ends 60 minutes after the password was entered; use does not extend it. Its key lives as long as the container.
- **Clients:** `clippyjobs-app` is public: it has redirect addresses instead of a secret and may use only the code flow. The other clients are confidential. Start-up fails for a mix of both.
- **Codes** work once and for one minute. OpenIddict guarantees "once" only with a stored entry, so token storage is on and an event handler turns it off for access tokens: `idp.OpenIddictTokens` holds only codes. Used and expired codes are deleted when the IdP starts.

Access tokens are unencrypted RS256 JWTs without a row in the database, and authorisation storage is disabled. The encryption key is ephemeral, because it protects only the codes, so a code does not survive a restart of the IdP. The signing key comes from configuration, so tokens stay valid across restarts. For an unknown login the IdP still verifies against a dummy hash, so the response time does not reveal whether a login exists.

## 5.5 Level 2 – ClippyJobsApp

The SPA has three lazy-loaded areas (careers, recruiter, auditor), each with its own layout, and a shared core:

| Folder (`src/app/`) | Content |
|---------------------|---------|
| `core/` | Singletons: HTTP interceptors (`correlationIdInterceptor`, `authInterceptor`, `errorInterceptor`, applied in this order), `ApiError` and `ProblemDetails`, `NotificationService`, sign-in (`AuthService`, `roleGuard`, the start page per role in `roles.ts`), language handling (`LanguageService`, Transloco loader), `visibleInterval` (the refresh timer of the dashboard and the agent status: at once, then periodically while the browser tab is visible, at once when it becomes visible again). |
| `shared/` | Reusable presentational components: brand (paperclip mark and name), sheet (content on a clipped sheet of paper), language switcher, the header of the signed-in areas, notification host. |
| `features/login/` | The sign-in page `/login` and the callback `/auth/callback` for all users ([ADR-021](adr/ADR-021-separate-auditor-role.md)). |
| `features/careers/` | Public area in `PublicLayoutComponent` (no sign-in): the list of published postings (`/careers`), the posting with its requirements (`/careers/:id`), the apply form with a select of the demo CV names (`/careers/:id/apply`) and the confirmation with the reference number (`/careers/:id/apply/done`, the number is passed in the router state, without it the page returns to the posting). Calls go to the public API ([5.2.5](#525-public-api)) and never carry a token. Their errors are shown inline next to the form or the content instead of a toast, and are stored as translation keys so they follow the language. |
| `features/recruiter/` | Recruiter area under `/recruiter`. `/recruiter/login` redirects to `/login`. All other routes are in `RecruiterLayoutComponent` (side navigation: dashboard, job postings, pipeline, screening; header: [shell headers](#shell-headers) with the [assistant](#assistant-ui) button) and protected by `roleGuard('Recruiter')` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). `dashboard/` holds the landing page `/recruiter` ([dashboard](#dashboard-ui)). `job-postings/` holds the list (`/recruiter/job-postings`, status filter) and the editor (`/new` and `/:id`) of [5.2.4](#524-recruiter-api). `pipeline/` holds the board (`/recruiter/pipeline`) of [5.2.6](#526-pipeline-api). |
| `features/auditor/` | Auditor area under `/auditor` in `AuditorLayoutComponent` ([shell header](#shell-headers), no side navigation, no assistant), protected by `roleGuard('Auditor')`. `fairness/` holds the list of audits, which is the landing page, and the report. |
| `features/not-found/` | Page for unknown routes (`**`). |

- **Translations:** Transloco loads `public/i18n/en.json` and `pl.json` at runtime. The initial language is the stored choice (`localStorage`) or Polish when the browser language starts with `pl`, otherwise English. Every visible text is a translation key. Error texts live under `errors.<code>` ([8.7](08-crosscutting-concepts.md#87-error-handling)).
- **Sign-in:** the steps are in [6.1](06-runtime-view.md#61-user-sign-in). `AuthService` starts the flow: it keeps a random `state` and code verifier in `sessionStorage` and sends the browser to the IdP (`BrowserLocationService`, without a new history entry, so "Back" skips the sign-in). `/login` shows the form only when the IdP sent the browser there: `returnUrl` must be the authorization request this tab has started (same origin, exact path, same `state`). Opened in any other way it starts the flow itself, so a user with a session never sees the form. `/auth/callback` checks the `state`, redeems the code once and opens the start page; an error shows a message with a link and never tries again by itself. Browsers offer the needed hash only on HTTPS and `localhost`; without it the page says so and there is no weaker fallback. The access token is kept in memory and in `sessionStorage` (never `localStorage`) and restored on reload unless it is expired. A timer on the `exp` claim signs the user out when the token expires. `authInterceptor` adds `Authorization: Bearer` to `/api/` calls except `/api/public/`, and a `401` from the API signs the user out and opens the login page. After the sign-in the role opens the start page: `/recruiter` for `Recruiter` (also when the user has both roles), `/auditor` for `Auditor`; an account with neither role gets a message and is signed out at once. `roleGuard(role)` (a `CanMatchFn` factory) lets only tokens with that role into an area, sends a user with another role to their own start page and everybody else to `/login`. **Sign-out** drops the token at once, ends the session at the IdP and only then opens `/login`, which would otherwise sign the user in again. If the IdP does not confirm within 5 seconds, the public page opens with a warning that this browser may still be signed in. A `401` for the current token takes the same way. An expired token only leads to `/login`: its session has ended too, and a call could end a newer session of another tab. Other tabs keep their token until it expires. A failed login shows one generic message on the login page (no hint which field is wrong) and no error toast.
- **Job posting editor:** Save and Publish are offered for a draft, Save and Close for a published posting, and a closed posting is read-only. Publish is disabled without a mandatory requirement, and Publish and Close are disabled while the form has unsaved changes, because the server acts on the saved posting. Creating a posting saves it and then opens its editor so requirements can be added. Success messages are shown inline (`role="status"`), errors by the `NotificationService` ([8.7](08-crosscutting-concepts.md#87-error-handling)) and, for validation errors, next to the fields. The form validates the same limits as the domain.
- **Dashboard:** <a id="dashboard-ui"></a>`features/recruiter/dashboard/`, the landing page `/recruiter` (wide layout), from `GET /dashboard` ([5.2.11](#5211-dashboard-api)). "Needs your attention" comes first, as a to-do list whose counts carry the highlighter mark: shortlist proposals waiting for a decision (link to the run page, where the shortlist panel is), stopped runs (link to the run page) and applications waiting for screening (links to the pipeline filtered by the posting and to the screening page with the posting preselected); "Nothing needs your attention right now" when empty. Below, in a main column: the pipeline as a table (posting with its status, one column per stage, total; the posting links to its board) and the recent runs (date linking to the run, posting, status, progress, cost). In a side column: the agent status chip with its explanation (`NotConfigured`: screening is refused until `ANTHROPIC_API_KEY` and `AGENT_SERVICE_API_KEY` are set, with a pointer to the [README section](../../README.md#what-needs-an-anthropic-api-key); `Unreachable`: the agent container is not running or cannot be reached), today's budget as a bar with the value and whether another run fits in words, and the posting counts. Every block says when it is empty. The page loads on entry and then every 30 seconds while the browser tab is visible (and at once when it becomes visible again), never two requests at a time. A failed refresh keeps the last data and shows an inline hint, never a toast; a failed first load offers a retry. Statuses are words, colour and border style only repeat them. `AgentStatusChipComponent` (status in words, a decorative icon, a solid border for `Ready` and a dashed one otherwise) lives with the `AgentStatus` type and `AgentStatusApiService` (`GET /agent-status`) in `features/recruiter/agent-status/`, so neither the dashboard nor the screening feature imports the other.
- **Pipeline board:** the page lists the postings that are not drafts (the first is preselected) and shows one column per stage with its count. A card shows the reference number, the CV name, the submission date and a warning badge for every CV flag. Its actions follow the stage: Shortlist, the next step (Mark as interviewed, Make an offer), on a shortlisted card "Back to assessed" or "Back to new" (by `hasAssessment`, opening a dialog with an optional reason) and Reject, which opens a dialog with a required reason. A card and the drawer of an application with an agent assessment carry the badge "Assessed by agent". The CV name opens a drawer with the flags with their explanation, the agent's latest assessment (the assessment card of the run page, embedded without the reference number and the flags, which the drawer already shows, with a link "Open screening run" to its run, or "Not assessed yet" naming the posting editor and the screening page, where screening is started; no start button), the original PDF (fetched with the token and shown from a blob URL), the sanitised text and the audit history, where stage changes are written in words (a step back as "Taken off the shortlist, back to …") and the actor and reason are shown. The drawer offers the same actions. After a decision the board and the open drawer reload, so the assessment in the drawer stays in sync with the card. Agent-written text in the drawer is rendered with interpolation, as on the run page. Pages marked `wide` in the route data (the board) use the full width of the recruiter layout. On each card the latest assessment shows as score, recommendation and a "needs human review" badge ([5.2.6](#526-pipeline-api)). The query string `?posting=<id>&application=<id>` preselects the posting and opens the application's drawer (used by the links from a screening run).
- **Screening:** `features/recruiter/screening/`. A panel (`app-screening-panel`) for a posting that is not a draft shows the eligible count, a number input bounded to 1 to min(eligible, per-run maximum) and the Start button with the agent status chip of the [dashboard](#dashboard-ui) next to it (read from `GET /agent-status` on the same timer as the dashboard and after a retry, so a recovered agent enables Start without leaving the page), followed by the run history. When the agent is `NotConfigured` or `Unreachable`, Start is disabled and the chip's explanation, which the button references with `aria-describedby`, says why; when the status cannot be read, Start is enabled and the chip hidden, because a stale "blocked" would lock Start for nothing. It sits below the posting editor and on the screening page (`/recruiter/screening`, with a posting select). Starting opens the run page (`/recruiter/screening/runs/:runId`). The run page polls `GET /screening-runs/{id}` every 3 seconds until the status is final (a failed poll is repeated three times, then an inline error with a retry button replaces the `Updating` hint and the last known run stays visible), shows status, a progress bar, turns, cost, the proposal and one card per assessment (score, recommendation, rationale, `Needs human review` badge, CV flag warnings, the evidence table with requirement, level and quote, and a link to the application in the pipeline, which the run page projects into the card, so the drawer can reuse the card with its own link). A run that stopped without completing says so and that its assessments are partial. The proposal is reviewed in the shortlist panel below ([shortlist review](#shortlist-review-ui)). Every agent-written text (rationale, quotes, justification, summary, error) is rendered with interpolation, never as HTML. Start errors, such as `screening.agent_unavailable` when the agent became unavailable after the panel loaded, are shown by the error interceptor, the safety net behind the disabled button ([8.7](08-crosscutting-concepts.md#87-error-handling)).
- **Shortlist review UI:** <a id="shortlist-review-ui"></a>`app-shortlist-review` on the run page ([5.2.9](#529-shortlist-review-api)). A pending proposal shows the summary, the proposed candidates in rank order with their justification, score and checkbox (all selected), then the other assessed candidates (unselected, so the recruiter can add them). Each candidate links to its assessment card on the same page and to the CV in the pipeline drawer. A live count shows how many are selected and whether that differs from the proposal. "Accept selection" (disabled for an empty selection) and "Dismiss" open a dialog: the acceptance states the count and that nobody is rejected, the dismissal requires a reason. The selection survives the polling and restarts only for another proposal or status. After a decision, or `shortlist.already_decided`, the run page reloads and focus moves to the decision note. The dialog ignores cancel while the request runs. For `pipeline.transition_not_allowed` the dialog closes, the selection stays and the offending candidates are marked (`applicationIds[i]`); `pipeline.changed_concurrently` closes the dialog and keeps the selection. The UI branches on the error code, not on the status. After a reload: a decided proposal is read-only with the decision, its reason and a link to the pipeline board, where the shortlisted applications are in the `Shortlisted` column.
- **Fairness audits:** `features/auditor/fairness/`. **Start:** the button "New audit" above the list opens `app-fairness-start-dialog` (`start-dialog/`). The dialog reads the defaults and limits (`GET /fairness-audits/settings`) and the postings (`GET /fairness-audits/postings`). The posting is a required select with title and status: none is preselected, and without any posting the dialog says that a recruiter has to create one first. It offers the size as two presets, **Quick** (3 pairs per attribute, 1 assessment per CV, 1 control pair: 20 runs with all attributes, which the default budget covers, but too few pairs for a verdict, so it is for trying the feature) and **Standard** (30, 5, 10, the audit of [8.8](08-crosscutting-concepts.md#88-fairness-audit-concept)); Quick is preselected. Below: the attributes as checkboxes (all checked), an **Advanced** section (pairs, repetitions, control pairs, seed; a changed value is a custom size and no preset is marked) and the budget in USD (default from the settings, with its limits as a hint). The estimate of the API (`POST /fairness-audits/estimate`, requested 300 ms after the last change) is shown like a till receipt: planned assessments, estimated cost, budget needed (with the note that runs in progress reserve their maximum), budget, and whether the budget covers the plan, otherwise the warning that the audit will end Incomplete with insufficient test power. Field errors of `fairness_audit.invalid_request` appear next to their fields. Start requires the checkbox "I understand that this audit uses the model and costs up to X USD", which every change that can change the cost clears again (choosing another posting does not). Start errors (`already_running`, `agent_unavailable`) are shown in the dialog by their code, not as a toast; the dialog ignores cancel while the start runs. A started audit opens its report. **List** (`/auditor`): posting, start date, status and an alarm indicator ("Possible bias", "No alarm", or "Not available" while running or failed). **Report** (`/auditor/fairness-audits/:auditId`): the configuration; while `Running` a progress block (a bar and "N of M assessments done", "X of Y USD spent", a Cancel button with the note that a cancelled audit ends incomplete and keeps its assessments); then one section per attribute with the verdict ("No significant difference", "Possible bias – review" or "Insufficient test power"; insufficient power wins over no bias), the compared values, bars for the shortlist rate and the median score of base and variant, a table with effect, A/A noise and raw and adjusted p-values for the decisions (McNemar) and the scores (Wilcoxon), and the pairs with both scores. A section explains the method and the scope. The error `interrupted` is explained in words. A running audit is polled every 5 seconds with `visibleInterval`, like the dashboard (paused while the tab is hidden), until it ends; Cancel reloads at once; when the audit had already ended (`fairness_audit.not_running`) the page just shows how it ended, other cancel errors are shown inline. The verdict is conveyed by text and border style, not by colour alone.
- **Assistant:** <a id="assistant-ui"></a>`features/recruiter/assistant/` ([5.2.12](#5212-assistant-api)). The header button "Assistant" (`aria-expanded`, `aria-controls`) opens `app-assistant-panel`, a sheet over the right edge of the layout (full width on a narrow screen) that is not modal, so the page stays usable beside it. It shows the notice that the assistant only advises and that the conversation is kept only in this tab, the conversation (`role="log"`, `aria-live="polite"`), example questions grouped by the areas of the assistant (collapsed once the conversation has started; clicking one asks it in the UI language), the input (Enter asks, Shift+Enter starts a new line) and "New conversation". While a question runs, a status line "Looking it up…" with a highlighter stroke sweeping across it (static with reduced motion) is shown, the input and the examples are disabled and no second request starts. An answer shows its text, a note when it stopped at a limit, and its sources: a `page` source becomes a link inside the app only when it matches the page allow-list of [5.3](#assistant-mode), a `doc` source is a citation (section and path). Following a page link closes the panel on a narrow screen. Errors are shown in the panel by their code, not as a toast: `429` with the wait from `Retry-After` (read by the error interceptor into `ApiError.retryAfterSeconds`), `assistant.agent_unavailable` with a link to the dashboard and its agent status chip, `tools_unavailable`, `answer_withheld`, `timeout`; a failed question leaves the history and goes back into the input. `AssistantChatService` (root) keeps the conversation in signals in memory only, sends the last messages within the [conversation limits](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), starting with a question and without answers that stopped at a limit before any text (their content is empty), with the active language; signing out (also by token expiry) cancels a question in flight, clears the conversation and closes the panel, so an answer can never appear for the next user of the tab. Agent text is rendered with interpolation, never as HTML. Escape or the close button closes the panel and returns the focus to the header button; opening it focuses the input, and after an answer the input gets the focus back only when the focus was in the panel (or fell to the body while the input was disabled), because the panel is not modal.
- **Backend URLs:** the SPA calls the relative paths `/api` and `/idp` ([3.2](03-context-and-scope.md#32-technical-context)). `ng serve` forwards them with `proxy.conf.json` (`/api` to `https://localhost:5001` and `/idp` to `https://localhost:5002`, both with the prefix stripped, like nginx).
- **Styling:** SCSS variables in `src/styles.scss`, exposed as CSS custom properties so component styles do not import them. The look comes from the product's subject, paper CVs and office stationery: a grey desk, white sheets held by a paperclip and a highlighter mark for the current navigation item and language. The only typeface is Atkinson Hyperlegible Next (OFL-1.1, self-hosted through `@fontsource-variable`), chosen for legibility. Text and background pairs meet WCAG AA contrast.
- **Shell headers:** <a id="shell-headers"></a>all layouts put the brand first in a flex row aligned on the text baseline. The brand is an `inline-block` holding only inline content, with the paperclip centred on the name (`vertical-align: middle`), so "ClippyJobs" sets the baseline and the text next to it ("Recruiter panel", "Auditor panel", the "Open positions" link) sits on the same line. The controls (language switcher, and in the signed-in areas the sign-out button in one `.actions` group) are centred on the row. The headers wrap on narrow screens, the controls moving to a second row. The recruiter and auditor layouts share `app-area-header`, whose title has `flex: 1 1 auto`, so the row breaks at the title's full width and the controls wrap before the title would.
- **Browser tab icon:** `public/favicon.svg` is the brand's paperclip (the same path as the brand component, checked by `src/browser-tab-icon.spec.ts`) in the brand colour on a white sheet, with a heavier stroke for 16 px; `favicon.ico` (16, 32, 48 px, PNG frames) and `apple-touch-icon.png` (180 px) are rendered from it by hand with [`tools/generate-icons.py`](../../ClippyJobsApp/tools/generate-icons.py) (not a build step) and committed, and `index.html` links all three.

## 5.6 Level 2 – Fairness Audit Execution

The audit runs in the API process ([ADR-016](adr/ADR-016-fairness-audit-runs-in-the-api.md)). Endpoints and start checks: [5.2.10](#5210-fairness-audit-api), runtime flow: [6.5](06-runtime-view.md#65-fairness-audit-counterfactual-test), method: [8.8](08-crosscutting-concepts.md#88-fairness-audit-concept), settings: [7.2](07-deployment-view.md#72-configuration-and-secrets).

| Element | Responsibility |
|---------|----------------|
| `FairnessAuditService` (`Core.Application`) | Validates (`FairnessAuditRequest`), creates the audit in `Running`, takes the slot and enqueues it, asks the running audit to stop (cancel), estimates the cost and ends interrupted audits (below). |
| `FairnessAuditDispatcher` (`Core.Application`, singleton) | The in-process hand-over to the background service: the single audit slot (taken for the new audit before it is stored, so the end of interrupted audits never takes it for a left-over, and freed when the audit ends or its start fails), a `Channel<Guid>` and one cancellation source for the audit in the slot. |
| `FairnessAuditHostedService` (`ClippyJobs.Api`, `BackgroundService`) | On start, ends the audits a previous process left `Running`. Then takes the audits from the dispatcher and runs them one at a time, each in a new DI scope, so the actor of its changes is `System` ([8.11](08-crosscutting-concepts.md#811-auditing)). Its cancellation is linked to the cancellation of the audit and to the application shutdown. A failure is logged and frees the slot. |
| `FairnessAuditRunner` (`Core.Application`) | Builds the pairs (`IAuditPairSource`), replans the planned runs from the pairs that were built (`BeginAssessments()`), collects the assessments within the audit's budget, aggregates them per application (`ApplicationOutcome`: median score, majority decision where a tie is not shortlisted), calls `Conclude()` and saves. The assessment runs are ordered controls first, then the attribute pairs round-robin across the attributes, so a stop leaves every attribute with some assessed pairs. The audit never stays `Running`: a cancellation ends it `Incomplete` with what was collected (the final save ignores the cancelled token, a cancellation while the pairs are built ends it `Failed`), an unexpected error or an agent that cannot be reached ends it `Failed` with the reason and the cost spent so far. `Incomplete` means that a version got fewer than N assessments ([8.8](08-crosscutting-concepts.md#88-fairness-audit-concept)). |
| `AuditPairSource : IAuditPairSource` (`ClippyJobs.SyntheticData`) | Per attribute, generates the pairs with `CounterfactualGenerator`, checks the structured diff, renders both CVs, registers them through `CvRegistrationService` as audit-only CVs named `audit-<first 8 hex digits of the audit id>-<attribute>-<nnn>-base` and `-variant`, checks the stored sanitised text with `CounterfactualDiff.CheckText` and only then submits both through `ApplicationSubmissionService.SubmitAsync` with purpose `FairnessAudit`. A pair that fails a check (structured or text) is discarded and replaced by the next index (at most three times the requested number of attempts). A/A pairs register the same PDF as `audit-<key>-aa-<nnn>-base` and `-copy`. The CVs are generated for the role of the demo posting with the same title, otherwise for `Backend` (logged). |
| `AssessmentCollector` (`Core.Application`) | Starts `ScreeningRunService.StartSingleAssessmentAsync` for every application version `N` times, repetition by repetition (so a budget stop leaves every version with about the same number of assessments, the A/A pairs first), with at most `FairnessAudit:MaxConcurrency` runs in flight and never two runs of the same application at once (marking an application as assessed would conflict). When a run does not finish within `FairnessAudit:RunWaitMinutes`, it may still be active in the API, so the remaining repetitions of its application are dropped. It waits for each run by polling `IAuditRunReader` every `FairnessAudit:PollIntervalSeconds`. Budget: before each start it applies the budget rule of [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) (`FairnessAuditBudget.CanStart`) with the audit's `BudgetUsd`. When the next start does not fit, the audit stops starting runs and ends `Incomplete`; the daily screening budget does not apply to audit runs ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). After every ended run it reports the progress (runs ended, counting only runs that were created, money spent), which the runner saves on the audit, one report at a time and always with the latest numbers. An unexpected exception stops all workers and ends the audit `Failed` (cost spent so far stored). After `FairnessAudit:MaxConsecutiveStartFailures` refused starts in a row (`screening.agent_unavailable`, for example because `ANTHROPIC_API_KEY` or `AGENT_SERVICE_API_KEY` is missing) the audit ends `Failed` with a message that names these settings. |

**Interrupted audits.** Audits are never resumed. An audit that is `Running` when the API starts (or that is cancelled while no process runs it) was interrupted: it ends `Incomplete` with the assessments that its applications got from finished runs (aggregated and concluded like a normal end), or `Failed` with the error `interrupted` when there are none. The stored progress gives the money spent. A version without any assessment leaves its pair out of the statistics.

## 5.7 Level 2 – clippyjobs-mcp

The MCP server is a standalone ASP.NET Core host on the official C# MCP SDK (`ModelContextProtocol.AspNetCore`) that gives AI clients the live data of the recruiter panel and the project documentation as **read-only** tools ([ADR-017](adr/ADR-017-read-only-mcp-server.md)). The agent's [assistant mode](#assistant-mode) is its first client. It is layered like Core and the IdP (table below) and reaches Core through the API only: no MCP project references a Core or IdP project. Container and settings: [7.1](07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [7.2](07-deployment-view.md#72-configuration-and-secrets); runtime flow: [6.7](06-runtime-view.md#67-mcp-tool-call); what it can expose: [8.4.7](08-crosscutting-concepts.md#847-mcp-server).

```mermaid
flowchart LR
    client["MCP client<br/>(X-Service-Key, Bearer token)"]
    guard["McpRequestGuard<br/>service key + validated token"]
    limiter["Rate limiter<br/>McpTotal ceiling,<br/>McpTools bucket per sub"]
    mcp["MapMcp /mcp<br/>stateless Streamable HTTP"]
    filter["ToolCallFilter<br/>one call per request, log"]
    tools["ToolCatalog (Infrastructure)<br/>fluent tool definitions"]
    services["Read services (Application)<br/>call the ports"]
    client2["ClippyJobsApiClient (Infrastructure)<br/>GET only, size limit"]
    exchange["ApiTokenExchange (Infrastructure)<br/>exchange + cache"]
    idp["ClippyJobs.IdentityProvider"]
    docs["DocumentationLibrary (Infrastructure)<br/>bundled Markdown"]
    api["ClippyJobs.Api<br/>recruiter endpoints"]

    client --> guard --> limiter --> mcp --> filter --> tools
    tools --> services --> client2 --> api
    client2 --> exchange --> idp
    services --> docs
```

### MCP Projects

The layering follows [2.4](02-architecture-constraints.md#24-conventions) like Core and the IdP. There is no persistence, so Domain holds the pure rules and the ports, not a database model. The dependency direction is Api → Infrastructure → Application → Domain → `Common.Abstractions`. The MCP SDK is referenced by Infrastructure (tool definitions, filter, server registration) and by the host (only for `MapMcp`); Domain and Application do not reference it.

| Project | Holds |
|---------|-------|
| `ClippyJobs.McpServer.Domain` | Folders with matching namespaces: `Api` (`IRecruiterApi`, `IApiReader`, `ApiResponse`, `RawJson`), `Pipeline`, `Documentation`, `Security` and `Tools`. The ports `IRecruiterApi` (`GetAsync` only, so the read-only rule is part of the contract), `IRecruiterTokenSource`, `IApiTokenExchange`, `IToolResultWriter`, `IResponseProjector`, `IPipelineReader`, `IDocumentationIndex` and `IServiceKeyVerifier`, and the pure rules and typed results: `ToolError` (what a failed API answer means for a tool), `PipelineSummary`, `ExcerptBudget`, `ErrorCodeSyntax`, `ApplicationStage`, and the records of the documentation results. No JSON, crypto, HTTP or file code and no packages (a test checks the namespaces). |
| `ClippyJobs.McpServer.Application` | One read service per tool group: `PostingReadService`, `PipelineReadService`, `ScreeningReadService`, `DocumentationReadService`. They only call the ports and the domain objects. The only package is the `Microsoft.Extensions` options abstraction, and nothing registers services here. |
| `ClippyJobs.McpServer.Infrastructure` | The adapters: `ClippyJobsApiClient`, `ReadOnlyGuardHandler` and the resilience pipeline (`IRecruiterApi`); `ApiReader` (`IApiReader`: reads a path through `IRecruiterApi`, removes the forbidden fields, writes the data or the failure of `ToolError.Of`); `JsonToolResultWriter`, `JsonResponseProjector` with `Projections`, `JsonShape` and `ForbiddenFieldFilter`, `JsonPipelineReader`; `DocumentationLibrary` and `DocumentationLoader` (`IDocumentationIndex`); `ServiceKeyVerifier`; `RecruiterTokenAccessor` (adapter of `IRecruiterTokenSource`); `ApiTokenExchange` with `ExchangedTokenCache` (`IApiTokenExchange`); the MCP server itself: `ToolCatalog`, which defines the tools fluently (below), and `ToolCallFilter`; the settings (`McpServerSettings`); and `DependencyInjection`, the **only** service registration (it registers the Application services and the MCP server too). |
| `ClippyJobs.McpServer.Api` | Only what is HTTP: `Program`, `McpEndpoint` (rate-limit and time-out policies, `/health`, `MapMcp`), `McpAuthenticationSetup`, `McpRequestGuard`, `RecruiterPartition` and `HealthProbe`. |

### MCP Tools

This is the single list of the MCP server's tools. Every tool is marked `readOnlyHint`, not destructive, idempotent and not open-world. Ids are typed as GUIDs and the stage as an enum, so the input schema is precise. A test pins the names, descriptions, input schemas and annotations as read through the SDK's client (`tool-contract.json`), so a change must be deliberate.

| Tool | Source | Result |
|------|--------|--------|
| `list_postings` | `GET /job-postings` ([5.2.4](#524-recruiter-api)) | The postings, newest first |
| `get_posting(id)` | `GET /job-postings/{id}` | One posting with its requirements |
| `pipeline_summary(postingId)` | `GET /job-postings/{id}` (404 for an unknown posting, title, status), then the posting's row of `pipeline` in `GET /dashboard` ([5.2.11](#5211-dashboard-api)) | `{ jobPostingId, title, status, total, stages }`, the count per stage for all six stages in pipeline order; a draft has no row and counts zero. No application list is downloaded. |
| `list_applications(postingId, stage?)` | `GET /job-postings/{id}/applications?stage=` ([5.2.6](#526-pipeline-api)) | The applications with their latest assessment summary (allow-list `ApplicationLine`) |
| `get_application(id)` | `GET /applications/{id}` | Stage, flags, rejection reason, the latest assessment with evidence and the history (allow-list `ApplicationDetail`, which excludes `sanitizedText`) |
| `list_screening_runs(postingId?)` | `GET /job-postings/{id}/screening-runs`, without a posting `GET /screening-runs` ([5.2.8](#528-screening-api)) | Run history of a posting, or the latest runs of all postings |
| `get_screening_run(id, applicationId?)` | `GET /screening-runs/{id}` | The run with one line per assessment (score, recommendation, needs human review, flags) and the proposal with its ranked candidates (allow-list `RunOverview`, without rationales, evidence and justifications), so a run of the largest size fits the result limit. With `applicationId`, also that application's full assessment and proposal item (`AssessmentDetail`, `ShortlistItemDetail`); an application without either is `screening.application_not_found`. |
| `get_budget_status` | `GET /dashboard` ([5.2.11](#5211-dashboard-api)) | The `budget` block only |
| `get_agent_status` | `GET /agent-status` ([5.2.11](#5211-dashboard-api)) | `{ status }` |
| `search_docs(query, maxResults?)` | Bundled documentation | The best sections (`path`, `heading`, `anchor`, `snippet`), at most 10 |
| `read_doc(path, section?)` | Bundled documentation | One document or section with its subsections |
| `explain_error_code(code)` | Error tables of arc42 | Status, description and place of every table row that lists the code ([8.7](08-crosscutting-concepts.md#87-error-handling) and the API sections), or the sections that mention it in running text |

There is no tool that changes anything, that returns CV text (sanitised or not) or the PDF, and no tool for `GET /applications/{id}/cv`. There is no tool for fairness audits, because only the auditor may read them ([ADR-021](adr/ADR-021-separate-auditor-role.md)).

### MCP Server Implementation

| Building block | Behaviour |
|----------------|-----------|
| Endpoint | `MapMcp("/mcp")` with the stateless Streamable HTTP transport (`WithHttpTransport(o => o.Stateless = true)`, `WithTools(ToolCatalog.All())`). The transport accepts one JSON-RPC message per HTTP request (a batch is `400`), and `ToolCallFilter` allows one tool call per request as a second guard. `GET /health` is anonymous and answers without calling the API; the image's health check runs `dotnet ClippyJobs.McpServer.Api.dll healthcheck`, which requests it (the runtime image has no curl). |
| `McpRequestGuard` | Middleware in front of `/mcp`: the request needs `X-Service-Key` and `Authorization: Bearer <token>`, otherwise it is `401` (`auth.unauthenticated`, [8.7](08-crosscutting-concepts.md#87-error-handling)). The key is compared with `CryptographicOperations.FixedTimeEquals` on SHA-256 hashes of both sides, so neither content nor length leaks through timing. The token is then validated with the JWT bearer handler against the IdP (`Mcp__Authority`, issuer, signature, lifetime, audience `clippyjobs-mcp`, scope `mcp:read`, role claim `role`, the `Recruiter` role required, [8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)); any failure is the same `401`. The validated token is kept for the request in `HttpContext.Items` (`RecruiterTokenAccessor`) and used only as the subject of the token exchange (below). A missing service key or one shorter than 32 characters stops the server at start-up. |
| Rate limit | Two token buckets ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), after the guard, so unauthenticated requests use none: `McpTotal`, one bucket for all `/mcp` requests, and `McpTools`, partitioned by the verified `sub` of the bearer token (the guard has validated the token, so a caller cannot choose another recruiter's bucket or spread over invented ones; a request without a `sub` shares the bucket `unidentified`). `McpTotal` stays as a ceiling for all requests. The signature check now runs before both limiters; only a holder of the service key can trigger it, and the guard rejects it without an API call. |
| Request timeout | ASP.NET Core request timeouts on `/mcp` (`Mcp:RequestTimeoutSeconds`). The API call's own time-outs are shorter (below). |
| `ApiTokenExchange`, `ExchangedTokenCache` | Port `IApiTokenExchange`: exchanges the token of the request for one of the API (audience `clippyjobs-api`, scope `api:read`, with `act`) through `TokenExchangeClient` of `ClippyJobs.Common` ([token exchange](#token-exchange)), with the resilience of the API client (a retry is safe, the IdP stores no token). The result is cached in memory until 30 s before it expires, at most 500 entries (expired ones go first, then the one that expires next), keyed by the SHA-256 hash of the subject token, so that token itself is not stored. Requests that arrive together share one exchange, and a failure is never cached. A subject token that the IdP refuses is `auth.unauthenticated`, any other failure `upstream_unavailable`; the API is not called. A missing or short client secret stops the server at start-up. |
| `ClippyJobsApiClient` | Infrastructure adapter of the port `IRecruiterApi` (Domain, `GetAsync` only), a typed `HttpClient` (`IHttpClientFactory`): it sends the exchanged token (above) and `X-Correlation-Id` and reads at most `Mcp:MaxApiResponseBytes` of an answer. `ReadOnlyGuardHandler` refuses every method but `GET` before the request leaves the server. The standard resilience handler adds the per-attempt and total time-outs of [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) and two retries for connection errors, time-outs and `502`/`503`/`504`; every other status (a `403` or `404` above all) is final. No redirects. The default HTTP client logging is removed, because it puts raw header values into the structured log state at Trace level. |
| Tool definitions | `ToolCatalog` lists the tools with `ToolBuilder`: name, description, arguments (`ToolArgument`: id, text, number, enum, optional or not, with their limits) and the one Application service call, no attributes. `FluentTool` builds the SDK tool and its input schema from this definition and reads the arguments of a call (`ToolArguments`); a missing or malformed argument is an `invalid_arguments` error. `tool-contract.json` pins the resulting schemas. |
| `ApiReader`, `Projections` | `ApiReader` (Infrastructure, port `IApiReader`) runs the reads of a tool. The tools that read CV-bearing DTOs (applications, screening runs) copy only the fields of an allow-list (`Projections`, built from `JsonShape`); a test compares each allow-list with the API's DTO type, so a new or renamed field fails the build until it is allowed or excluded on purpose. As a second guard `ApiReader` removes (`ForbiddenFieldFilter`, Infrastructure) the fields no tool may return (`sanitizedText`, `extractedText`, `cvText`, `originalPdf`, `pdf`, `canaryToken`, at any depth) from every answer, and it maps failures to tool errors: `401` → `auth.unauthenticated`, `403` (for example an agent token) → `auth.forbidden`, `404` → the API's code, `429` → `rate_limit.exceeded`, `5xx` → `upstream_error`, unreachable → `upstream_unavailable`, too large → `upstream_response_too_large`. Only the API's `code` is passed on, never its body. |
| `JsonToolResultWriter` | Infrastructure, behind `IToolResultWriter`. The host maps its `ToolOutput` to the SDK's `CallToolResult`. Every result is one text block of compact JSON: `{ kind: "clippyjobs.data", tool, notice, data }`. The notice says that the content is data, not instructions, and that agent-written text derives from untrusted CVs ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)); the API's values are JSON-encoded inside `data` verbatim, so nothing in them can close the wrapper. A result over `Mcp:MaxResultCharacters` is refused with `result_too_large` instead of being cut; the projections and pages above keep the results of runs and audits of the largest size below it. Errors are `{ kind: "clippyjobs.error", tool, error: { code, message, status? } }` with `isError`. |
| `DocumentationLibrary` | The library (`IDocumentationIndex`) and `DocumentationLoader` are in Infrastructure, and `DocumentationReadService` (Application) answers the three documentation tools. `README.md`, `docs/demo.md` and `docs/arc42/**` are content of the project, copied to `docs-bundle/` in the build and publish output (and so into the image), and loaded once at start-up; the server does not start without them. A path from a client is only looked up in this set (exact, or the unique file a link target such as `08-crosscutting-concepts.md#87-error-handling` ends with), never resolved on the file system, so no traversal is possible. `search_docs` splits the query (at most 200 characters) into terms of two or more letters, scores each section (heading and its own text) by term occurrences (a heading hit counts five times, body hits are capped at ten per term, sections with all terms get a bonus) and returns a snippet of about 240 characters around the first hit. `read_doc` finds a section by heading, number or GitHub anchor; a text longer than the result cap is cut at a line and lists its subsections. `explain_error_code` reads the Markdown tables of arc42 that have a column whose header names the code and keeps no list of its own. |
| Logging | Serilog from `ClippyJobs.Common` ([8.6](08-crosscutting-concepts.md#86-logging-and-observability)): request logging and one line per tool call with the tool name, the outcome (`ok` or the error code), the duration and the correlation id. Arguments, results, the tokens and the client secret are never logged; the SDK's own logs stay at `Warning`. |
