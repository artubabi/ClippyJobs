# 5. Building Block View

## 5.1 Level 1 – System Containers

```mermaid
flowchart TB
    candidate["👤 Candidate"]
    recruiter["👤 Recruiter"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA, nginx]<br/>Careers portal + recruiter panel"]
        idp["ClippyJobs.IdentityProvider<br/>[ASP.NET Core]<br/>Credential check, RS256 JWT, JWKS"]
        api["ClippyJobs.Api<br/>[ASP.NET Core minimal API]<br/>Public, recruiter and agent endpoints"]
        core["ClippyJobs.Core.*<br/>[.NET libraries]<br/>Domain, Application, Infrastructure"]
        sched["ClippyJobs.Scheduling<br/>[.NET Worker]<br/>Periodic jobs"]
        audit["ClippyJobs.FairnessAudit<br/>[.NET console]<br/>Counterfactual test"]
        migr["ClippyJobs.DbMigrator<br/>[.NET console, DbUp]<br/>Schema + seed execution"]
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
    sched --> core
    audit --> core
    audit --> synth
    migr --> db
    migr --> synth
    synth --> core
    core --> db
    api --> agent
    agent --> api
    agent --> idp
    agent --> anthropic
```

| Building block | Responsibility | Kind |
|----------------|----------------|------|
| `ClippyJobsApp` | Public part (no sign-in): careers portal with published postings and the application form (PDF + e-mail). Recruiter panel (signed in): postings, candidates and CVs, pipeline (kanban), screening results with justifications and flags, shortlist, interview calendar, fairness audit reports. | Frontend |
| `ClippyJobs.Api` | HTTP host with three endpoint groups: `/api/public/*` (anonymous, rate limited), `/api/*` (`Recruiter` policy) and `/api/agent/*` (`Agent` policy). JWT authentication, policy-based authorisation, input validation, ProblemDetails. Delegates to `Core.Application` services and contains no domain logic. | Host (core) |
| `ClippyJobs.Core.Domain` | Entities (rich entities), value objects, domain rules, domain events, repository and port interfaces. | Library (core) |
| `ClippyJobs.Core.Application` | Use-case services: orchestrating entity and port calls, transactions (Unit of Work), mapping to DTOs. | Library (core) |
| `ClippyJobs.Core.Infrastructure` | `ClippyJobsDbContext` and EF Core mappings, repository implementations, `HttpAgentClient`, `PdfCvTextExtractor`, `RuleBasedCvSanitizer`, `SystemClock`, DI registration. | Library (core) |
| `ClippyJobs.IdentityProvider` | Verifies the recruiter's login and password (hash comparison) and the agent's service credentials, issues RS256 JWTs, publishes JWKS. | Host (non-core) |
| `ClippyJobs.Scheduling` | Thin host for periodic jobs. Calls `Core.Application` services (interview reminders, slot expiry, agent run timeouts) and contains no domain logic of its own. | Host (non-core) |
| `ClippyJobs.FairnessAudit` | Builds counterfactual pairs, has the agent assess them, computes statistics and stores the report. | Console (non-core) |
| `ClippyJobs.DbMigrator` | Executes the schema SQL scripts (DbUp) and then, when `SEED_SYNTHETIC_DATA=true`, the seeder from `ClippyJobs.SyntheticData`. | Console (non-core) |
| `ClippyJobs.SyntheticData` | Structured CV and posting templates, protected-attribute dictionaries, rendering CVs to PDF, counterfactual variant generator and demo-data seeder. The seeder submits applications through `Core.Application` services, so synthetic PDFs go through the same extraction and sanitisation as applications from the careers portal. | Library (non-core) |
| `clippyjobs-agent` | HTTP server accepting run requests, Claude Agent SDK configuration (system prompt, tools, limits), reporting the run outcome to the API. | Service (non-core) |

.NET project dependencies:

```mermaid
flowchart BT
    domain["Core.Domain"]
    application["Core.Application"]
    infra["Core.Infrastructure"]
    api["Api"]
    sched["Scheduling"]
    audit["FairnessAudit"]
    migr["DbMigrator"]
    synth["SyntheticData"]
    idp["IdentityProvider"]

    application --> domain
    infra --> domain
    infra --> application
    api --> application
    api --> infra
    sched --> application
    sched --> infra
    synth --> application
    audit --> application
    audit --> infra
    audit --> synth
    migr --> synth
    migr --> infra
```

`Core.Domain` depends on nothing, including EF Core. `IdentityProvider` does not depend on Core.

## 5.2 Level 2 – ClippyJobs.Core

### 5.2.1 Domain Modules

```mermaid
flowchart LR
    subgraph domain["Core.Domain"]
        jobs["Jobs<br/>JobPosting, JobRequirement"]
        cand["Candidates<br/>Candidate, CvDocument"]
        pipe["Pipeline<br/>Application, PipelineStage"]
        scr["Screening<br/>ScreeningRun, Assessment,<br/>RequirementEvidence, ShortlistProposal"]
        intv["Interviews<br/>InterviewSlot, Interview"]
        fair["Fairness<br/>FairnessAuditRun, CounterfactualPair,<br/>FairnessResult"]
        aud["Auditing<br/>AuditLogEntry"]
        ports["Ports<br/>IRepository&lt;T&gt;, IUnitOfWork,<br/>IAgentClient, ICvTextExtractor,<br/>ICvSanitizer, IClock"]
    end
    pipe --> jobs
    pipe --> cand
    scr --> pipe
    intv --> pipe
    fair --> scr
```

| Module | Key entities and behaviour |
|--------|----------------------------|
| Jobs | `JobPosting`: `AddRequirement()`, `Publish()`, `Close()`. A posting cannot be published without mandatory requirements, and requirements of a closed posting cannot be edited. Only `Published` postings accept applications. `JobRequirement`: description, kind (`Mandatory`/`NiceToHave`), weight. |
| Candidates | `Candidate`: e-mail from the application form, `IsSynthetic` always `true`, created by `Submit()`. `CvDocument`: `OriginalPdf`, `ExtractedText` (visible text), `SanitizedText`, `Flags`, `AttachSanitized()`. The PDF file and unsanitised text never reach the agent. |
| Pipeline | `Application` (candidate × posting): `Stage`, `Purpose` (`Recruitment`/`FairnessAudit`), `SubmittedAt`, `MarkAssessed()`, `Shortlist()`, `MoveTo()`, `Reject(actor, reason)`. Enforces allowed transitions (see [8.1](08-crosscutting-concepts.md#81-domain-model)). |
| Screening | `ScreeningRun`: job posting, requested number of CVs, the selected applications, limits, cost; `Start()`, `RecordAssessment()`, `Complete(turns, cost)`, `Fail()`, `TimeOut()`. `Assessment`: score 0–100, recommendation (`Shortlist`/`Hold`/`NotRecommended`), rationale, list of `RequirementEvidence` (requirement, level of fulfilment, CV quote). `ShortlistProposal`: the agent's proposal; `Accept()`/`Modify()`/`Dismiss()` by the recruiter. |
| Interviews | `InterviewSlot`: time range, `Reserve()`/`Release()`, `Expire()`. `Interview`: `Schedule()` (only for shortlisted applications, without conflicts), `Reschedule()`, `Cancel()`, `Complete()`. |
| Fairness | `FairnessAuditRun`: configuration (posting, attributes, number of pairs, repetitions), `RecordOutcome()`, `Conclude()`. `CounterfactualPair`: base CV, variant, changed attribute. `FairnessResult`: statistics and p-values per attribute, alarm flag. |
| Auditing | `AuditLogEntry`: actor (`Candidate`/`Recruiter`/`Agent`/`System`), action, entity, reason, `CorrelationId`, timestamp. |

### 5.2.2 Application Services (Core.Application)

Services are small and map to use cases. Examples:

| Service | Use case |
|---------|----------|
| `JobPostingService` | Create a posting, edit requirements, publish, close |
| `PublicJobBoardQueryService` | Read published postings for the careers portal (no internal data) |
| `CandidateIntakeService` | Accept an application (careers portal, seeder, audit) with a PDF CV: check that the posting is published, validate the file, extract text (`ICvTextExtractor`), sanitise (`ICvSanitizer`), create `Candidate`, `CvDocument` and `Application` |
| `ScreeningRunService` | Start a run for a posting and a requested number of CVs (selects the oldest not-yet-assessed applications, checks the daily budget), send it to the agent (`IAgentClient`), handle completion and timeouts |
| `AgentToolService` | Handle agent tool calls: run-scoped reads, accepting assessments and proposals |
| `AssessmentValidator` | Validate the agent's output (score range, existing requirements, quotes present in the CV) |
| `ShortlistReviewService` | Accept, modify or dismiss a shortlist proposal (recruiter) |
| `PipelineService` | Move applications through the pipeline and reject them (recruiter only) |
| `InterviewSchedulingService` | Slots, scheduling, rescheduling and cancelling interviews |
| `InterviewReminderService` | Create due reminders (called by Scheduling) |
| `FairnessReportQueryService` | Read fairness audit reports for the UI |

### 5.2.3 Infrastructure

| Element | Responsibility |
|---------|----------------|
| `ClippyJobsDbContext` + `IEntityTypeConfiguration<T>` | Maps Domain entities onto the schema created by DbUp, backing fields for rich entities |
| Repositories (`JobPostingRepository`, `ApplicationRepository`, …) | Implement the repository interfaces from Domain |
| `HttpAgentClient : IAgentClient` | Sends run requests to `clippyjobs-agent` (`POST /runs`) with the service key, timeouts, retries |
| `PdfCvTextExtractor : ICvTextExtractor` | Extracts text from PDF within limits (size, pages, time). Skips and flags hidden content: text in the background colour, microscopic text, text outside the page area, hidden layers, annotations and metadata. Rejects encrypted PDFs and PDFs with JavaScript or embedded files. |
| `RuleBasedCvSanitizer : ICvSanitizer` | Unicode normalisation, removal of invisible characters, detection of instruction patterns addressed to the model |
| `SystemClock : IClock` | System time (replaceable in tests) |

## 5.3 Level 2 – clippyjobs-agent

```mermaid
flowchart LR
    http["HTTP API<br/>POST /runs, GET /health"]
    runner["RunExecutor<br/>ClaudeAgentOptions, limits,<br/>run outcome report"]
    prompt["System prompt<br/>assessment rules, CV = data"]
    tools["In-process MCP server<br/>ClippyJobs tools"]
    apiclient["ClippyJobsApiClient<br/>Agent token from IdP"]
    sdk["Claude Agent SDK"]

    http --> runner
    runner --> sdk
    runner --> prompt
    sdk --> tools
    tools --> apiclient
    runner --> apiclient
```

### Agent Tools and Permissions

The agent has **only** the tools listed below. Built-in SDK tools (Bash, Read, Write, Edit, Glob, Grep, WebFetch, WebSearch, Task) are disabled, and `allowed_tools` contains only the tools from this list. Every tool works in the context of one `ScreeningRun`, and the API rejects references to resources outside the run.

| Tool | API endpoint (`Agent` policy) | Permission | Description |
|------|-------------------------------|------------|-------------|
| `get_job_requirements` | `GET /api/agent/runs/{runId}/job` | read | Title, description and requirements of the posting, with identifiers |
| `list_candidates` | `GET /api/agent/runs/{runId}/applications` | read | Identifiers of the applications included in the run |
| `get_candidate_cv` | `GET /api/agent/runs/{runId}/applications/{applicationId}/cv` | read | **Sanitised** full CV text (see the [isolated environment assumption](02-architecture-constraints.md#23-assumptions)) and sanitisation flags. The e-mail from the application form is not exposed. |
| `submit_assessment` | `POST /api/agent/runs/{runId}/assessments` | propose | Score 0–100, recommendation, rationale and per-requirement evidence. Validated by the API. |
| `propose_shortlist` | `POST /api/agent/runs/{runId}/shortlist-proposal` | propose | Ordered list of applications with a justification. Requires assessments of all listed applications. |

The agent has no tools to reject candidates, change pipeline stages, schedule interviews, contact candidates, access the Internet, the file system or a shell.

`POST /api/agent/runs/{runId}/completion` (completion report: status, number of turns, cost) is called by `RunExecutor` itself after the SDK loop ends. It is not a tool available to the model.
