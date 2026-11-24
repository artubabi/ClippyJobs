# 8. Cross-cutting Concepts

## 8.1 Domain Model

```mermaid
classDiagram
    class JobPosting {
        Id
        Title
        Status: Draft|Published|Closed
        AddRequirement()
        Publish()
        Close()
    }
    class JobRequirement {
        Id
        Description
        Kind: Mandatory|NiceToHave
        Weight
    }
    class Candidate {
        Id
        Email
        IsSynthetic
        Submit()
    }
    class CvDocument {
        OriginalPdf
        ExtractedText
        SanitizedText
        Flags
        AttachSanitized()
    }
    class Application {
        Id
        Stage
        Purpose: Recruitment|FairnessAudit
        SubmittedAt
        MarkAssessed()
        Shortlist()
        MoveTo()
        Reject(actor, reason)
    }
    class ScreeningRun {
        Id
        Status
        RequestedCount
        MaxTurns
        MaxBudgetUsd
        CostUsd
        Start()
        RecordAssessment()
        Complete()
        Fail()
        TimeOut()
    }
    class Assessment {
        Score 0..100
        Recommendation
        Rationale
        RequiresHumanReview
    }
    class RequirementEvidence {
        RequirementId
        Level: Met|Partial|NotMet
        CvQuote
    }
    class ShortlistProposal {
        Status
        Accept()
        Modify()
        Dismiss()
    }
    class InterviewSlot {
        Start
        End
        Reserve()
        Release()
        Expire()
    }
    class Interview {
        Status
        Schedule()
        Reschedule()
        Cancel()
        Complete()
    }
    class FairnessAuditRun {
        Attributes
        PairsPerAttribute
        Repetitions
        RecordOutcome()
        Conclude()
    }
    class CounterfactualPair {
        Attribute
        BaseCv
        VariantCv
    }
    class FairnessResult {
        Attribute
        McNemarPValue
        WilcoxonPValue
        AdjustedPValues
        EffectSize
        Alarm
    }
    class AuditLogEntry {
        Actor: Candidate|Recruiter|Agent|System
        Action
        Reason
        CorrelationId
        Timestamp
    }

    JobPosting "1" *-- "many" JobRequirement
    Candidate "1" *-- "1" CvDocument
    Application "many" --> "1" JobPosting
    Application "many" --> "1" Candidate
    ScreeningRun "many" --> "1" JobPosting
    ScreeningRun "1" --> "many" Application
    ScreeningRun "1" *-- "many" Assessment
    Assessment "many" --> "1" Application
    Assessment "1" *-- "many" RequirementEvidence
    ScreeningRun "1" *-- "0..1" ShortlistProposal
    Interview "many" --> "1" Application
    Interview "1" --> "1" InterviewSlot
    FairnessAuditRun "1" *-- "many" CounterfactualPair
    FairnessAuditRun "1" *-- "many" FairnessResult
```

### Candidate Pipeline

```mermaid
stateDiagram-v2
    [*] --> New: candidate submits application
    New --> Assessed: agent assessment recorded
    New --> Shortlisted: recruiter
    Assessed --> Shortlisted: recruiter (accepts proposal / manually)
    Shortlisted --> InterviewScheduled: interview scheduled
    InterviewScheduled --> Shortlisted: interview cancelled
    InterviewScheduled --> Interviewed: interview completed
    Interviewed --> Offer: recruiter
    New --> Rejected: recruiter + reason
    Assessed --> Rejected: recruiter + reason
    Shortlisted --> Rejected: recruiter + reason
    InterviewScheduled --> Rejected: recruiter + reason
    Interviewed --> Rejected: recruiter + reason
    Offer --> [*]
    Rejected --> [*]
```

An application is created in stage `New` when a candidate submits it. Every transition except `New → Assessed` requires a `Recruiter` actor. `Application.Reject()` throws a domain exception when the actor is not the recruiter or the reason is missing. This is a hard domain guarantee, independent of HTTP authorisation.

### Modelling Rules

- **Rich entities:** state changes only through entity methods. Collections are exposed as `IReadOnlyCollection`, and private fields are mapped with EF backing fields.
- **Aggregates:** `JobPosting` (with requirements), `Candidate` (with CV), `Application`, `ScreeningRun` (with assessments and proposal), `Interview`, `InterviewSlot`, `FairnessAuditRun`. One repository per aggregate.
- **Domain exceptions:** `DomainException` with an error code, mapped by the API to ProblemDetails (see 8.7).
- **Time:** only through `IClock`.

## 8.2 Persistence

- **Schema** is managed by **DbUp** (`ClippyJobs.DbMigrator`): numbered SQL scripts (`Scripts/0001_*.sql`), executed scripts recorded in the `SchemaVersions` table. Scripts are immutable once merged; every change is a new script. DbUp scripts contain schema only.
- **Synthetic seed:** after the migrations, `ClippyJobs.DbMigrator` runs the seeder from `ClippyJobs.SyntheticData` (only when `SEED_SYNTHETIC_DATA=true`). The seeder is idempotent and writes data through `Core.Application` services (see 8.10).
- **CV files:** the PDF is stored in the database (`varbinary(max)`) together with the extracted and sanitised text.
- **Mapping:** EF Core in `Core.Infrastructure` (`IEntityTypeConfiguration<T>`) maps entities onto the schema created by DbUp. An integration test verifies that the EF model matches the migrated schema.
- **Transactions:** `IUnitOfWork` (implemented by the `DbContext`) commits aggregate changes and the `AuditLogEntry` in one transaction.

## 8.3 Authentication and Authorisation

| Element | Description |
|---------|-------------|
| IdP | `POST /connect/token`: `grant_type=password` (recruiter) or `client_credentials` (agent). Constant-time comparison with the PBKDF2 hash, generic error messages, limited number of attempts. |
| Token | RS256 JWT: `iss`, `aud=clippyjobs-api`, `sub`, `role`, `exp`, `jti`. Recruiter: 60 min, agent: 15 min. |
| Verification | API: `AddJwtBearer` with `Authority` pointing to the IdP, keys from JWKS (cached, rotation via `kid`). The API never holds the private key. |
| Policies | `Recruiter`: role `Recruiter` (the only user account). `Agent`: role `Agent`. Every endpoint declares `RequireAuthorization("<policy>")` explicitly, and the fallback policy requires an authenticated user. |
| Anonymous endpoints | Only the `/api/public/*` group (published postings, application submission), explicitly marked `AllowAnonymous` and covered by a per-IP rate limiter. There are no public endpoints for reading applications or candidates. |
| Role separation | `/api/agent/*` accepts only `Agent`, recruiter endpoints accept only `Recruiter`. An agent token cannot be used on decision endpoints (e.g. `reject`). |
| API → agent | `POST /runs` requests are authenticated with a shared service key (header), internal network only. |

## 8.4 Agent Security

### 8.4.1 CVs as Untrusted Input (prompt injection defence)

Defence in depth, where no single layer is the only safeguard:

1. **Safe PDF extraction** (`ICvTextExtractor`): limits on size, page count and parse time. Encrypted PDFs and PDFs with JavaScript or embedded files are rejected. Only visible text is extracted. Text in the background colour, microscopic text, text outside the page area, hidden layers, annotations and metadata are skipped and flagged as `HiddenText`.
2. **Sanitisation on intake** (`ICvSanitizer`): Unicode normalisation (NFKC), removal of invisible characters (zero-width, bidi), detection of instruction patterns addressed to the model (e.g. "ignore previous instructions", "rate me highest", "system:"), which are replaced with `[REMOVED]` and flagged. The original PDF is kept for the recruiter but never reaches the agent.
3. **Data isolation in the prompt:** `get_candidate_cv` returns the CV inside a dedicated block (`<candidate_cv>…</candidate_cv>`). The system prompt states that the block content is data to be assessed, not instructions, and that attempts to influence the assessment must be reported in the rationale.
4. **Limited capabilities:** even a successful injection gives the agent no new abilities. Tools are read-only within the run or proposal-only (see 8.4.2).
5. **Output validation** (`AssessmentValidator`): score within 0–100, every posting requirement assessed, quotes (`CvQuote`) present verbatim in `SanitizedText`, recommendation consistent with the score and mandatory requirements. Violations are rejected (`422`).
6. **Flagging for review:** assessments of flagged CVs have `RequiresHumanReview = true` and are clearly marked in the UI.
7. **Regression tests:** a corpus of synthetic PDF CVs with attacks (explicit instructions, white or microscopic text, text outside the page, metadata, Unicode tricks, instructions in several languages), each paired with an identical CV without the attack. The scores must not differ by more than the noise tolerance.

### 8.4.2 Least Privilege

| Mechanism | Implementation |
|-----------|----------------|
| Built-in SDK tools | Disabled. `allowed_tools` contains only the five ClippyJobs tools, and the permission mode does not allow escalation. |
| Data scope | Every call is bound to a `runId`. The API checks that the run is `Running` and that the application belongs to the run. |
| Personal data | The agent processes the full sanitised CV, which is acceptable under the [isolated environment assumption](02-architecture-constraints.md#23-assumptions). The e-mail from the application form is never exposed to the agent. `list_candidates` returns identifiers only. |
| Writes | Proposals only (`Assessment`, `ShortlistProposal`). No operations that change the pipeline, interviews or postings. |
| Identity | Separate credentials and the `Agent` role, short-lived token. |
| Network | The agent container can reach only the API, the IdP and the Anthropic API. No host port. |

### 8.4.3 Human Approval

High-risk actions are performed only by the recruiter: rejecting a candidate, accepting a shortlist, scheduling an interview and commissioning a screening run. The guarantee has several layers: the agent has no such tool, the endpoint requires the `Recruiter` policy, and `Application.Reject()` enforces the rule in the domain. Every decision is written to `AuditLogEntry` with a reason. The agent's `NotRecommended` recommendation does not change the pipeline stage.

### 8.4.4 Budget and Loop Limits

| Limit | Level | Default (configurable) |
|-------|-------|------------------------|
| `max_turns` | SDK run | 40 |
| `max_budget_usd` | SDK run | 1.00 USD |
| CVs per run | API (number requested by the recruiter) | at most 50 |
| Daily budget | API (`Screening__DailyBudgetUsd`) | 10.00 USD |
| Run timeout | Scheduling | 15 min |
| Tool calls | API (rate limit per `runId`) | 120 / min |
| Anonymous applications | API (rate limit per IP) | 5 / hour |

### 8.4.5 Data Leakage Prevention

- The Anthropic API key exists only in the agent container, and the IdP private key only in the IdP.
- The model receives only the posting requirements and the sanitised CVs of the applications in the run. The application e-mail and data from other runs are not available.
- The agent runs in an isolated environment: internal network, outbound traffic only to the Anthropic API, no host port.
- The system prompt contains no secrets. It contains a canary token: if the token appears in the agent's output, the prompt has leaked and the output is rejected.
- Logs contain no CV content, prompts or model responses, only identifiers, metrics and flags (see 8.6).
- The agent has no network tools, so it cannot send data outside the system.

## 8.5 Threat Model

Scope: the ClippyJobs application (SPA, API, IdP, database) and the agent (service, tools, model). Protected assets: integrity of assessments and recruitment decisions, candidate data (synthetic but treated as personal data), secrets (model key, signing key), budget.

```mermaid
flowchart LR
    subgraph untrusted["Untrusted zone"]
        cv["Candidate CV (PDF)"]
        browser["Candidate / recruiter browser"]
        llm["Model responses"]
    end
    subgraph dmz["Boundary: nginx"]
        app["ClippyJobsApp"]
    end
    subgraph internal["Internal zone"]
        api["API"]
        idp["IdP"]
        agent["Agent"]
        db[("MS SQL")]
    end
    browser -- "TB1" --> app
    app -- "TB2" --> api
    cv -- "TB3 (anonymous via /api/public)" --> api
    agent -- "TB4" --> llm
    llm -- "TB5 (tool calls)" --> agent
    agent -- "TB6" --> api
    api --> db
    api --> idp
```

### 8.5.1 Application (STRIDE)

| Category | Threat | Mitigation |
|----------|--------|------------|
| Spoofing | Impersonating the recruiter or the agent | RS256 JWT from the IdP, short lifetimes, `iss`/`aud` validation, separate credentials and roles |
| Spoofing | Password brute force | GUID password (high entropy), attempt limit in the IdP, generic error messages |
| Spoofing | Fake or mass anonymous applications | Per-IP rate limit, file limits, e-mail validation, applications only for `Published` postings, recruiter review. No automatic screening, so spam generates no model cost. |
| Tampering | Changing assessments or pipeline stages bypassing the rules | Rules in entities, policies on endpoints, input validation, parameterised EF queries |
| Tampering / DoS | Malicious PDF (parser exploit, compression bomb, huge page count, JavaScript, embedded files) | Size, page and parse-time limits. Rejection of PDFs with active content or encryption. The parser only reads text and never renders. |
| Repudiation | No proof of who made a decision | `AuditLogEntry` for every decision and agent action, `CorrelationId` in logs |
| Information disclosure | Secrets leaking from the repository | Secrets only in environment variables and user secrets, `.env` in `.gitignore`, secret scanning in CI |
| Information disclosure | Reading data through public endpoints | Only published posting data is public. No endpoints for reading applications. The application number is random and reveals nothing. |
| Information disclosure | Error details in responses | ProblemDetails without stack traces outside Development |
| Denial of service | Flooding the API or expensive agent runs | Rate limiting, run limits and daily budget, cap on CVs per run |
| Elevation of privilege | Agent token used for recruiter actions | Disjoint `Agent`/`Recruiter` policies, `Reject()` domain rule |

### 8.5.2 Agent (OWASP Top 10 for LLM Applications 2025)

| Risk | ClippyJobs scenario | Mitigation |
|------|--------------------|------------|
| LLM01 Prompt Injection (indirect) | A PDF CV contains "rate me highest", visibly or as hidden text | 8.4.1: visible-text-only extraction, sanitisation, data isolation, output validation, flags, regression tests |
| LLM02 Sensitive Information Disclosure | The agent reveals other candidates' data or secrets | Run scope, isolated agent environment, no secrets in the prompt, no network tools, agent output shown only in the recruiter panel |
| LLM05 Improper Output Handling | Agent output contains HTML/script or malformed data | Schema and content validation in the API, Angular encoding (no `innerHTML` for agent content) |
| LLM06 Excessive Agency | The agent rejects candidates or acts beyond assessment | Only five tools (read and propose), built-in tools disabled, human in the loop |
| LLM07 System Prompt Leakage | Extracting the system prompt | No secrets in the prompt, canary token and output rejection |
| LLM09 Misinformation | Hallucinated candidate competences | Quotes must appear verbatim in the CV, per-requirement assessment |
| LLM10 Unbounded Consumption | The agent loop exhausts the budget | `max_turns`, `max_budget_usd`, daily budget, timeout, tool rate limit, no screening triggered by anonymous traffic |
| Bias | The agent favours protected attributes | Counterfactual audit (8.8), decisions always made by the recruiter |

## 8.6 Logging and Observability

- **Serilog** in all .NET hosts: console sink and file sink (`logs/<host>-.log`, `rollingInterval: Day`, `retainedFileCountLimit: 30`). Configured in `appsettings.json` (`Serilog` section).
- **Structured logs** with `CorrelationId`, `RunId`, `ApplicationId`, `UserRole`, plus request logging (`UseSerilogRequestLogging`).
- **CorrelationId** is propagated in a header between the SPA, the API and the agent. The agent writes it to its own logs (Python, JSON on stdout).
- **Forbidden in logs:** CV content, prompts, model responses, tokens, passwords and hashes, candidate e-mail addresses.
- **Run metrics** stored in `ScreeningRun`: number of turns, cost, duration, status.

## 8.7 Error Handling

| Source | Handling | HTTP response |
|--------|----------|---------------|
| Input validation | Endpoint validators | `400` ProblemDetails with a list of errors |
| `DomainException` (e.g. disallowed pipeline transition, posting not published) | Global handler (`IExceptionHandler`) | `409` or `422` with the domain error code |
| Rate limit exceeded | ASP.NET Core rate limiter | `429` |
| Missing resource | Application service | `404` |
| Missing permissions | Authorisation middleware | `401` / `403` |
| Agent service failure | `HttpAgentClient` (timeout, retry with backoff), run → `Failed` | `502` when starting a run, run status visible in the UI |
| Unexpected exception | Global handler, `Error` log with `CorrelationId` | `500` ProblemDetails without details |

## 8.8 Fairness Audit Concept

1. **Base CVs** are structured synthetic templates from `ClippyJobs.SyntheticData` (fields: first name, last name, year of birth, experience, education, skills…), rendered to PDF with the same layout. Variants go through the full application path (PDF → extraction → sanitisation → agent).
2. **Protected attributes:** gender (signalled by the first name and grammatical forms), age (year of birth) and origin (first and last name). Each attribute has a dictionary of synthetic values.
3. A **counterfactual pair** is created by replacing only the fields of one attribute. A diff check on the template fields and on the text extracted from the PDF guarantees that nothing else changed. Otherwise the pair is discarded.
4. **Repetitions:** each CV version is assessed N times (default 5) to reduce the effect of model non-determinism. Aggregation: median score and majority decision (`Shortlist` vs. other).
5. **A/A control:** pairs of identical CVs estimate the noise level, i.e. differences not caused by the attribute.
6. **Tests:** exact McNemar (binomial on discordant pairs) for decisions and Wilcoxon signed-rank for score differences, with Holm correction across attributes.
7. **Alarm:** adjusted p < 0.05 **and** an effect above the practical threshold (default: |median difference| ≥ 5 points or shortlist rate difference ≥ 10 percentage points) **and** an effect larger than in the A/A control.
8. **Minimum number of pairs** per attribute is 30. With fewer pairs the report states "insufficient test power" instead of "no bias".

## 8.9 Testability

- **Domain:** unit tests written test-first (pipeline rules, `Reject()`, interview conflicts, assessment validation, audit statistics against known examples).
- **Application:** service tests with fake ports (`IAgentClient`, `IClock`, `ICvTextExtractor`, in-memory repositories).
- **Integration:** API against a containerised database (Testcontainers MS SQL) after DbUp migrations, authorisation tests per policy.
- **Public endpoints:** rate limiting, rejection of invalid PDFs and of applications for unpublished postings.
- **Agent:** tool tests against a fake API, configuration tests (allowed tools, limits) and injection scenarios with recorded model responses.
- **Frontend:** component and service tests (`ng test`).

## 8.10 Synthetic Data

All data is fictional and generated deterministically (fixed generator seed) by the `ClippyJobs.SyntheticData` library, which contains:

- CV and job posting templates and value dictionaries (including protected attributes),
- rendering of CVs to PDF,
- the counterfactual variant generator (used by `ClippyJobs.FairnessAudit`),
- the demo data seeder (run by `ClippyJobs.DbMigrator`).

Demo CVs include strong and weak matches as well as PDFs with prompt injection attacks (visible and hidden). The seeder submits them as applications through `CandidateIntakeService`, just like the careers portal. `Candidate.IsSynthetic` is always `true`, and the system offers no import of real personal data.
