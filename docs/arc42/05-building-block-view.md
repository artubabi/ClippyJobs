# 5. Building Block View

[← Back to contents](README.md)

## 5.1 Level 1 – System Containers

```mermaid
flowchart TB
    candidate["👤 Candidate"]
    recruiter["👤 Recruiter"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA, nginx]<br/>Careers portal + recruiter panel"]
        idp["ClippyJobs.IdentityProvider<br/>[ASP.NET Core, OpenIddict]<br/>Users, clients, roles, JWT"]
        api["ClippyJobs.Api<br/>[ASP.NET Core minimal API]<br/>Public, recruiter and agent endpoints"]
        core["ClippyJobs.Core.*<br/>[.NET libraries]<br/>Domain, Application, Infrastructure"]
        audit["ClippyJobs.FairnessAudit<br/>[.NET console]<br/>Counterfactual test"]
        migr["ClippyJobs.DbMigrator<br/>[.NET console, DbUp]<br/>Schemas + seed execution"]
        synth["ClippyJobs.SyntheticData<br/>[.NET library]<br/>CV templates, dictionaries, PDF, seeder"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]<br/>Agent loop + tools"]
        db[("MS SQL")]
    end
    anthropic["Anthropic API"]

    candidate --> app
    recruiter --> app
    app --> api
    app --> idp
    api --> core
    audit --> core
    audit --> synth
    migr --> db
    migr --> synth
    synth --> core
    core --> db
    idp --> db
    api --> agent
    agent --> api
    agent --> idp
    agent --> anthropic
```

| Building block | Responsibility | Kind |
|----------------|----------------|------|
| `ClippyJobsApp` | Public part (no sign-in): careers portal with published postings and the application form (choice of a predefined CV). Recruiter panel (signed in): postings, pipeline (kanban), CVs, screening results with justifications and flags, shortlist, fairness audit reports. English and Polish UI. | Frontend |
| `ClippyJobs.Api` | HTTP host with three endpoint groups: `/api/public/*` (anonymous, rate limited), `/api/*` (`Recruiter` policy) and `/api/agent/*` (`Agent` policy). JWT validation, policy-based authorisation, input validation, `ErrorHandlingMiddleware`. Hosts the run-timeout background service. Delegates to `Core.Application` services and contains no domain logic. | Host (core) |
| `ClippyJobs.Core.Domain` | Entities (rich entities), value objects, domain rules, `FriendlyException`s, repository and port interfaces. | Library (core) |
| `ClippyJobs.Core.Application` | Use-case services: orchestrating entity and port calls, transactions (Unit of Work), mapping to DTOs. | Library (core) |
| `ClippyJobs.Core.Infrastructure` | `ClippyJobsDbContext` and EF Core mappings, audit interceptor, repository implementations, `HttpAgentClient`, `PdfCvTextExtractor`, `RuleBasedCvSanitizer`, `SystemClock`, DI registration. | Library (core) |
| `ClippyJobs.IdentityProvider` | Separate host, independent of Core and of the business domain ([5.4](#54-level-2--clippyjobsidentityprovider)). Authenticates users and clients and issues JWTs with their roles. | Host (non-core) |
| `ClippyJobs.Hosting` | Small shared library for all .NET hosts (including the IdP): Serilog setup, correlation id, `ErrorHandlingMiddleware`, forwarded headers and the per-client-IP token bucket rate limiter ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). No domain code and no reference to Core: hosts register their own exception mappings ([8.7](08-crosscutting-concepts.md#87-error-handling)). | Library (shared) |
| `ClippyJobs.FairnessAudit` | Builds counterfactual pairs, has the agent assess them, computes statistics and stores the report. | Console (non-core) |
| `ClippyJobs.DbMigrator` | Executes the DbUp scripts for the Core schema and the `idp` schema, then (when `SEED_SYNTHETIC_DATA=true`) runs the seeder from `ClippyJobs.SyntheticData`. | Console (non-core) |
| `ClippyJobs.SyntheticData` | CV and posting templates, protected-attribute dictionaries, rendering CVs to PDF, counterfactual variant generator and demo-data seeder ([8.10](08-crosscutting-concepts.md#810-synthetic-data)). | Library (non-core) |
| `clippyjobs-agent` | HTTP server accepting run requests, Claude Agent SDK configuration (system prompt, tools, limits), reporting the run outcome to the API ([5.3](#53-level-2--clippyjobs-agent)). | Service (non-core) |

.NET project dependencies (hosts reference only `Core.Infrastructure`, which brings `Application` and `Domain` transitively):

```mermaid
flowchart BT
    domain["Core.Domain"]
    application["Core.Application"]
    infra["Core.Infrastructure"]
    api["Api"]
    audit["FairnessAudit"]
    migr["DbMigrator"]
    synth["SyntheticData"]

    application --> domain
    infra --> application
    api --> infra
    synth --> application
    audit --> infra
    audit --> synth
    migr --> infra
    migr --> synth
```

`Core.Domain` depends on nothing, including EF Core. The IdP projects do not depend on Core ([5.4](#54-level-2--clippyjobsidentityprovider)).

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
        ports["Ports<br/>IRepository&lt;T&gt;, IUnitOfWork,<br/>IAgentClient, ICvTextExtractor,<br/>ICvSanitizer, IClock, ICurrentActorAccessor"]
    end
    pipe --> jobs
    pipe --> cand
    scr --> pipe
    fair --> scr
```

| Module | Key entities and behaviour |
|--------|----------------------------|
| Jobs | `JobPosting`: `Create()`, `Edit()`, `AddRequirement()`, `RemoveRequirement()`, `Publish()`, `Close()`. A posting cannot be published without a mandatory requirement, the last mandatory requirement of a published posting cannot be removed, and a closed posting cannot change at all. Only `Published` postings accept applications. Limits: title 200, description 4000 and requirement description 500 characters, weight 1 to 5. Violations throw `FriendlyException`s ([codes](#524-recruiter-api)). `JobRequirement`: description, kind (`Mandatory`/`NiceToHave`), weight, position (insertion order). |
| Candidates | `Candidate`: unique `CvName` (value object: lowercase letters, digits and single hyphens, at most 100 characters), `IsSynthetic` always `true`, created by `Register()` when a CV is seeded. It cannot be registered before the CV is sanitised. `CvDocument`: `OriginalPdf`, `ExtractedText` (visible text), `SanitizedText`, `Flags` (`HiddenText`, `InstructionPattern`, `InvisibleCharacters`), `AttachSanitized()`, `IsSuspicious`. The PDF file and unsanitised text never reach the agent. Candidate changes are audited, the CV content is not copied into the audit trail. |
| Pipeline | `Application` (candidate × posting, one per pair; the class is named `JobApplication` because `Application` clashes with the `Core.Application` namespace): `Stage`, `Purpose` (`Recruitment`/`FairnessAudit`), `SubmittedAt`, `ReferenceNumber` (10 random characters of the Crockford base32 alphabet, not sequential), `RejectionReason` (also the `AuditReason`, [8.11](08-crosscutting-concepts.md#811-auditing)), `MarkAssessed()` (`New → Assessed`, a no-op in every other stage, [8.1](08-crosscutting-concepts.md#candidate-pipeline)), `Shortlist(actor)`, `MoveTo(stage, actor)`, `Reject(actor, reason)`. `Submit()` creates an application in stage `New` and requires a published posting unless the purpose is `FairnessAudit`. Enforces the allowed transitions and the recruiter-only rule ([8.1](08-crosscutting-concepts.md#candidate-pipeline)). |
| Screening | `ScreeningRun` (aggregate root): job posting, purpose, mode (`Shortlist`/`SingleAssessment`), requested number of CVs, the selected applications (fixed at creation), limits, turns, cost, canary token, status (`Pending` → `Running` → `Completed`/`LimitExceeded`/`Failed`, or `TimedOut`), `Version` (incremented by every change, see [5.2.7](#527-agent-api)); `Start()`, `EnsureAcceptsToolCalls()` (only `Running`), `Includes()`, `EnsureNotAssessed()`, `RecordAssessment()`, `EnsureCanPropose()`, `ProposeShortlist()`, `Complete()`, `Fail()`, `TimeOut()`. `Assessment`: score 0–100, recommendation (`Shortlist`/`Hold`/`NotRecommended`), rationale, `RequiresHumanReview`, list of `RequirementEvidence` (requirement, level `Met`/`Partial`/`NotMet`, CV quote). `ShortlistProposal`: the agent's ranked proposal, status `PendingReview`; `Accept()`/`Dismiss()` by the recruiter follow with the review ([task 15](../analysis/tasks/15-shortlist-review.md)). Assessments and the proposal are `IAggregateMember`s of the run. |
| Fairness | `FairnessAuditRun`: configuration (posting, attributes, number of pairs, repetitions), `RecordOutcome()`, `Conclude()`. `CounterfactualPair`: base CV, variant, changed attribute. `FairnessResult`: statistics and p-values per attribute, alarm flag. |
| Auditing | `AuditLogEntry`, written automatically ([8.11](08-crosscutting-concepts.md#811-auditing)). |

### 5.2.2 Application Services (Core.Application)

Services are small and map to use cases. Examples:

| Service | Use case |
|---------|----------|
| `JobPostingService` | Create a posting, edit it, add and remove requirements, publish, close, read and list (returns DTOs, saves through `IUnitOfWork`) |
| `PublicJobBoardQueryService` | Read published postings (title, description, requirement text and kind, no weights or counts) and the names of the available CVs for the careers portal |
| `CvRegistrationService` | Register a PDF CV under a unique name (seeder, fairness audit): extract text (`ICvTextExtractor`), sanitise (`ICvSanitizer`), create `Candidate` and `CvDocument` |
| `ApplicationSubmissionService` | Apply with a registered CV (`cvName`) to a posting and create an `Application`. A posting that is unknown or not published is `404` for candidates, so draft postings cannot be discovered. |
| `ScreeningRunService` | Start a run for a posting and a requested number of CVs, send it to the agent (`IAgentClient`), handle completion and time out stale runs |
| `AgentToolService` | Handle agent tool calls: run-scoped reads, accepting assessments and proposals, the completion report ([5.2.7](#527-agent-api)) |
| `AssessmentValidator` | Validate the agent's output ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 5): a pure static function, rules and codes in [5.2.7](#527-agent-api) |
| `ShortlistReviewService` | Accept, modify or dismiss a shortlist proposal (recruiter) |
| `PipelineService` | List the applications of a posting, read one with its audit history and original CV, shortlist, move and reject them. The actor comes from `ICurrentActorAccessor`, so a decision by anyone but the recruiter fails in the domain ([5.2.6](#526-pipeline-api)). |
| `FairnessReportQueryService` | Read fairness audit reports for the UI |

### 5.2.3 Infrastructure

| Element | Responsibility |
|---------|----------------|
| `ClippyJobsDbContext` + `IEntityTypeConfiguration<T>` | Maps Domain entities onto the schema created by DbUp, backing fields for rich entities |
| `AuditSaveChangesInterceptor` | Writes `AuditLogEntry` rows for changed aggregates ([8.11](08-crosscutting-concepts.md#811-auditing)) |
| `CurrentActorAccessor : ICurrentActorAccessor` | Resolves the actor from the authenticated user's roles, `Candidate` for anonymous requests and `System` outside HTTP requests |
| Repositories (`JobPostingRepository`, `ApplicationRepository`, …) | Implement the repository interfaces from Domain. `JobPostingRepository` loads postings with their requirements. |
| `HttpAgentClient : IAgentClient` | Sends run requests to `clippyjobs-agent` (`POST /runs`) with the service key, timeouts, retries |
| `PdfCvTextExtractor : ICvTextExtractor` | Safe extraction of visible text with PdfPig, with hidden content flagged and active content rejected ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 1) |
| `RuleBasedCvSanitizer : ICvSanitizer` | Deterministic sanitisation and flagging ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence), layer 2) |
| `PipelineReader : IPipelineReader`, `AuditTrailReader : IAuditTrailReader` | Read models for the recruiter pipeline (applications with CV name and flags, sanitised text, original PDF) and the audit entries of one entity. Only `Recruitment` applications are visible to the reader, so audit applications never reach the pipeline. |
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
| `GET /public/cvs` | `200` list of the available CV names (`cvName`) |
| `POST /public/job-postings/{id}/applications` `{ cvName }` | `201 { referenceNumber }`, rate limited per client IP (`PublicSubmissions`, [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) |

Errors of the submission: `404 job_posting.not_found`, `404 cv.not_found`, `409 application.already_submitted` (one application per CV and posting), `400 validation_failed` with `errors.cvName` (`required`, `invalid`, `too_long`) and `429 rate_limit.exceeded`. Two requests for the same CV and posting at the same time give one `201` and `409` for the rest. The domain additionally refuses a recruitment application to a posting that is not published (`422 application.posting_not_published`). The public flow answers `404` before it gets there, so the text exists for other callers of the domain, such as the fairness audit. The application is stored in stage `New`, and the audit entry has the actor `Candidate` ([8.11](08-crosscutting-concepts.md#811-auditing)).

### 5.2.6 Pipeline API

Mapped in the `Recruiter` group like [5.2.4](#524-recruiter-api). Only applications with the purpose `Recruitment` exist for these endpoints, an audit application is `404`. An agent token gets `403` on all of them ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)).

| Endpoint | Result |
|----------|--------|
| `GET /job-postings/{id}/applications?stage=` | `200` list, newest first: `id`, `referenceNumber`, `cvName`, `stage`, `submittedAt`, `flags` (names of the CV flags). `404 job_posting.not_found` for an unknown posting. |
| `GET /applications/{id}` | `200` detail: the list fields plus `jobPostingId`, `sanitizedText` (never the unsanitised text), `rejectionReason` and `history` (`actor`, `action`, `reason`, `occurredAt`, from the audit trail) |
| `GET /applications/{id}/cv` | `200` original PDF with `application/pdf`, `Content-Disposition: inline`, `X-Content-Type-Options: nosniff` and `Cache-Control: no-store` (personal data) |
| `POST /applications/{id}/shortlist` | `204` |
| `POST /applications/{id}/move` `{ stage }` | `204`, only `Interviewed` (from `Shortlisted`) and `Offer` (from `Interviewed`); `Shortlisted` has its own endpoint and `Rejected` needs a reason |
| `POST /applications/{id}/reject` `{ reason }` | `204`, the reason is stored and audited |

Errors:

| Code | Status | When |
|------|--------|------|
| `pipeline.application_not_found` | 404 | Unknown application, or one that is not a recruitment application |
| `pipeline.transition_not_allowed` | 409 | The transition is not in the state diagram ([8.1](08-crosscutting-concepts.md#candidate-pipeline)), including a move to `Rejected` or `Assessed` and any change of a terminal stage |
| `pipeline.changed_concurrently` | 409 | Another request changed the stage between load and save (`Stage` is an EF concurrency token), so a final stage cannot be overwritten. The recruiter reloads and decides again |
| `pipeline.reason_required` / `pipeline.reason_too_long` | 422 | Rejection without a reason (blank counts as none) / reason over 1000 characters |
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

## 5.3 Level 2 – clippyjobs-agent

```mermaid
flowchart LR
    http["HTTP API<br/>POST /runs, GET /health"]
    runner["RunExecutor<br/>ClaudeAgentOptions, limits,<br/>run outcome report"]
    prompt["System prompt<br/>assessment rules, CV = data"]
    tools["In-process MCP server<br/>ClippyJobs tools"]
    apiclient["ClippyJobsApiClient<br/>token from IdP"]
    sdk["Claude Agent SDK"]

    http --> runner
    runner --> sdk
    runner --> prompt
    sdk --> tools
    tools --> apiclient
    runner --> apiclient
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
| HTTP API | `POST /runs` with `{ runId, mode, canaryToken, maxTurns?, maxBudgetUsd? }` answers `202` and runs the loop as a background task. The header `X-Service-Key` is compared in constant time (`401` otherwise), `X-Correlation-Id` is taken over when valid. A `runId` that was already accepted is `409`. `GET /health` is anonymous and is the only anonymous endpoint (no `/docs` or OpenAPI). Accepted run ids are kept in memory only: the API is the source of truth for run state. In degraded mode `POST /runs` is `503` (`agent.not_configured`) before the key is even checked, and an empty `X-Service-Key` is never accepted. |
| `TokenClient` | `client_credentials` token from the IdP, cached and renewed 30 s before expiry. The API client renews it once after a `401`. |
| `ClippyJobsApiClient` | One typed method per endpoint of the [contract](../analysis/contracts/agent-tools.md), `Authorization` and `X-Correlation-Id` on every call, 30 s timeout, no redirects. |
| Tools | `build_tools` creates the tools of [this table](#agent-tools-and-permissions) for one run. The `runId` comes from a closure, the model never supplies it, and `propose_shortlist` exists only in `Shortlist` mode. An application id given by the model must be a GUID before it is used in a URL. API errors (including the `422` field errors) are returned to the model as an error tool result with `code` and `errors`. |
| `get_candidate_cv` | Returns the text in `<candidate_cv application_id="…">…</candidate_cv>` followed by the flags. A tag-like `<candidate_cv` inside the CV text is replaced, so the CV cannot close the data block ([8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence) layer 3). |
| SDK options | Only the `mcp__clippyjobs__*` tools of the run's mode are allowed, `tools=[]` and `disallowed_tools` switch off the built-in tools (checked against the CLI: the `init` message then lists exactly the `mcp__clippyjobs__*` tools of the mode, so `tools=[]` does not hide them), `permission_mode="dontAsk"`, `strict_mcp_config`, no setting sources, no `cwd`, `--no-session-persistence` and `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1` for the CLI. `max_turns` and `max_budget_usd` come from the request but never exceed the configured values ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). |
| System prompt | `prompts/system.md` (versioned in the file), the canary token of the run replaces the `{{canary_token}}` placeholder. |
| `RunExecutor` | Maps the SDK `ResultMessage` to the completion report: `success` is `Completed`, `error_max_turns` and `error_max_budget_usd` are `LimitExceeded`, everything else, a missing result or an exception is `Failed`. The `error` is a short code (subtype or exception type), never model output. The loop is limited by the wall-clock time in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) (`Failed`, `error="timeout"`), and a cancelled task (shutdown) reports `Failed`, `error="cancelled"` before it ends. Turns and cost of an SDK error without a result message are taken from the error data. The report is always sent. If the API rejects `Completed` with `422` (e.g. no proposal), a `Failed` report follows. |
| Logging | JSON on stdout (uvicorn loggers included, no access log, SDK logger muted because its messages can carry CLI output) with `correlationId`, `runId`, event names, turns and cost. No CV text, prompts or model output. |

## 5.4 Level 2 – ClippyJobs.IdentityProvider

The IdP is **domain-agnostic**: it knows only **users** (login, password hash, role names) and **clients** (client id, secret, role names). `Recruiter` and `Agent` are plain role strings provisioned from configuration. The IdP writes them into the token as `role` claims, and only the API gives them meaning through its policies ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)).

It is a separate ASP.NET Core host in its own container and stores its data in the shared MS SQL database in the dedicated `idp` schema. It follows the same layering as Core:

```mermaid
flowchart BT
    idomain["IdentityProvider.Domain<br/>User, roles, IUserRepository"]
    iapp["IdentityProvider.Application<br/>credential validation, claims"]
    iinfra["IdentityProvider.Infrastructure<br/>IdpDbContext (schema idp),<br/>OpenIddict EF Core stores, provisioning"]
    ihost["IdentityProvider.Api<br/>OpenIddict server endpoints"]

    iapp --> idomain
    iinfra --> iapp
    ihost --> iinfra
```

| Element | Responsibility |
|---------|----------------|
| `IdentityProvider.Api` | OpenIddict server: `/connect/token` (`password` and `client_credentials` grants), discovery, JWKS. The token request is handled by a minimal API endpoint (OpenIddict passthrough). Rate limit (`Token` policy) on the token endpoint. Console helpers: `hash <password>` prints a password hash, `generate-key` prints an RSA signing key. |
| `IdentityProvider.Domain` | `User` (login, password hash, roles) with credential verification. `IUserRepository`. |
| `IdentityProvider.Application` | Validates credentials and builds the claims principal (`sub`, `role` claims). |
| `IdentityProvider.Infrastructure` | `IdpDbContext` (schema `idp`) with OpenIddict EF Core stores and `Users`/`UserRoles`. Verifies passwords with the ASP.NET Core Identity `PasswordHasher` (PBKDF2). Provisions the users, clients and roles from configuration at start-up (idempotent upsert, entries removed from the configuration are not deleted). |

Domain and Application projects are added only when they carry real logic. A minimal start is Api + Infrastructure.

Access tokens are unencrypted RS256 JWTs, so OpenIddict token and authorisation storage are disabled (no row per issued token) and only an ephemeral encryption key is registered, because the server requires one for token types the IdP never issues. The signing key comes from configuration, so tokens stay valid across restarts. The `password` grant accepts anonymous clients (the SPA has no client id). For an unknown login the IdP still verifies against a dummy hash, so the response time does not reveal whether a login exists.

## 5.5 Level 2 – ClippyJobsApp

The SPA has two lazy-loaded areas, each with its own layout, and a shared core:

| Folder (`src/app/`) | Content |
|---------------------|---------|
| `core/` | Singletons: HTTP interceptors (`correlationIdInterceptor`, `authInterceptor`, `errorInterceptor`, applied in this order), `ApiError` and `ProblemDetails`, `NotificationService`, sign-in (`AuthService`, `recruiterGuard`), language handling (`LanguageService`, Transloco loader). |
| `shared/` | Reusable presentational components: brand (paperclip mark and name), sheet (content on a clipped sheet of paper), language switcher, notification host, placeholder page. |
| `features/careers/` | Public area in `PublicLayoutComponent` (no sign-in): the list of published postings (`/careers`), the posting with its requirements (`/careers/:id`), the apply form with a select of the demo CV names (`/careers/:id/apply`) and the confirmation with the reference number (`/careers/:id/apply/done`, the number is passed in the router state, without it the page returns to the posting). Calls go to the public API ([5.2.5](#525-public-api)) and never carry a token. Their errors are shown inline next to the form or the content instead of a toast, and are stored as translation keys so they follow the language. |
| `features/recruiter/` | Recruiter area under `/recruiter`. The login page `/recruiter/login` is public. All other routes are in `RecruiterLayoutComponent` (side navigation: job postings, pipeline, screening, fairness audits, sign-out button) and protected by `recruiterGuard` ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). `job-postings/` holds the list (`/recruiter/job-postings`, status filter) and the editor (`/new` and `/:id`) of [5.2.4](#524-recruiter-api). `pipeline/` holds the board (`/recruiter/pipeline`) of [5.2.6](#526-pipeline-api). |
| `features/not-found/` | Page for unknown routes (`**`). |

- **Translations:** Transloco loads `public/i18n/en.json` and `pl.json` at runtime. The initial language is the stored choice (`localStorage`) or Polish when the browser language starts with `pl`, otherwise English. Every visible text is a translation key. Error texts live under `errors.<code>` ([8.7](08-crosscutting-concepts.md#87-error-handling)).
- **Sign-in:** `AuthService.login` posts the form-encoded `password` grant to `/idp/connect/token`. The access token is kept in memory and in `sessionStorage` (never `localStorage`) and restored on reload unless it is expired. A timer on the `exp` claim signs the user out when the token expires. `authInterceptor` adds `Authorization: Bearer` to `/api/` calls except `/api/public/`, and a `401` from the API signs the user out and opens the login page. `recruiterGuard` (a `CanMatchFn`) lets only tokens with the `Recruiter` role into the recruiter area. A failed login shows one generic message on the login page (no hint which field is wrong) and no error toast.
- **Job posting editor:** Save and Publish are offered for a draft, Save and Close for a published posting, and a closed posting is read-only. Publish is disabled without a mandatory requirement, and Publish and Close are disabled while the form has unsaved changes, because the server acts on the saved posting. Creating a posting saves it and then opens its editor so requirements can be added. Success messages are shown inline (`role="status"`), errors by the `NotificationService` ([8.7](08-crosscutting-concepts.md#87-error-handling)) and, for validation errors, next to the fields. The form validates the same limits as the domain.
- **Pipeline board:** the page lists the postings that are not drafts (the first is preselected) and shows one column per stage with its count. A card shows the reference number, the CV name, the submission date and a warning badge for every CV flag. Its actions follow the stage: Shortlist, the next step (Mark as interviewed, Make an offer) and Reject, which opens a dialog with a required reason. The CV name opens a drawer with the original PDF (fetched with the token and shown from a blob URL), the sanitised text, the flags with their explanation and the audit history, where stage changes are written in words and the actor and reason are shown. The drawer offers the same actions. After a decision the board and the open drawer reload. Pages marked `wide` in the route data (the board) use the full width of the recruiter layout. The score and the assessment summary on a card come with the screening results ([task 14](../analysis/tasks/14-screening-runs.md)).
- **Backend URLs:** the SPA calls the relative paths `/api` and `/idp` ([3.2](03-context-and-scope.md#32-technical-context)). `ng serve` forwards them with `proxy.conf.json` (`/api` to `localhost:5000` and `/idp` to `localhost:5001`, both with the prefix stripped, like nginx).
- **Styling:** SCSS variables in `src/styles.scss`, exposed as CSS custom properties so component styles do not import them. The look comes from the product's subject, paper CVs and office stationery: a grey desk, white sheets held by a paperclip and a highlighter mark for the current navigation item and language. The only typeface is Atkinson Hyperlegible Next (OFL-1.1, self-hosted through `@fontsource-variable`), chosen for legibility. Text and background pairs meet WCAG AA contrast.
