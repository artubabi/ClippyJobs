# 8. Cross-cutting Concepts

[← Back to contents](README.md)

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
        CvName
        IsSynthetic
        Register()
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
        ReferenceNumber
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
        EnsureAcceptsToolCalls()
        RecordAssessment()
        ProposeShortlist()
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
        Dismiss()
    }
    class FairnessAuditRun {
        Attributes
        PairsPerAttribute
        Repetitions
        ControlPairs
        Status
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
        Actor: Candidate|Recruiter|Auditor|Agent|System
        Action
        EntityType
        EntityId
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
    FairnessAuditRun "1" *-- "many" CounterfactualPair
    FairnessAuditRun "1" *-- "many" FairnessResult
```

### Candidate Pipeline

```mermaid
stateDiagram-v2
    [*] --> New: candidate applies with a CV
    New --> Assessed: agent assessment recorded
    New --> Shortlisted: recruiter
    Assessed --> Shortlisted: recruiter (accepts proposal / manually)
    Shortlisted --> Interviewed: recruiter (interview held outside the system)
    Shortlisted --> Assessed: recruiter steps back, has an agent assessment (+ optional reason)
    Shortlisted --> New: recruiter steps back, no agent assessment (+ optional reason)
    Interviewed --> Offer: recruiter
    New --> Rejected: recruiter + reason
    Assessed --> Rejected: recruiter + reason
    Shortlisted --> Rejected: recruiter + reason
    Interviewed --> Rejected: recruiter + reason
    Offer --> [*]
    Rejected --> [*]
```

An application is created in stage `New` when a candidate applies. Every transition except `New → Assessed` requires a `Recruiter` actor. `New → Assessed` is the only effect of the agent: `MarkAssessed()` does nothing in any other stage, so an application a recruiter has already moved keeps its stage. `Application.Reject()` throws a `FriendlyException` when the actor is not the recruiter or the reason is missing. `MoveTo()` covers only `Shortlisted → Interviewed` and `Interviewed → Offer` (`Shortlist()` is the only way to `Shortlisted`, `Unshortlist()` the only way back from it, and a move to `Rejected` must go through `Reject()` so the reason cannot be skipped), and `Offer` and `Rejected` are final.

**Stepping back from the shortlist.** `Unshortlist(actor, hasAssessment, reason?)` takes an application back out of `Shortlisted` (task 22): to `Assessed` when it has an agent assessment, otherwise to `New` (it was shortlisted by hand without one). Whether an assessment exists is not stored: an application has one when an assessment of a `Recruitment` run references it, the same rule that selects its latest assessment ([5.2.6](05-building-block-view.md#526-pipeline-api)), and the service passes it in. The `Stage` concurrency token does not cover that lookup, so if the agent stores an assessment of a hand-shortlisted application between the lookup and the save, the step back goes to `New` although an assessment exists and a later run may screen it again; this small window is accepted because it needs a still running screening run that includes an application the recruiter has already shortlisted by hand, and the only harm is a repeated assessment. The reason is optional and audited ([8.11](#811-auditing)). No other stage steps back: `Interviewed` and `Offer` stay forward-only and a rejection cannot be undone. Stepping back changes only the stage: an accepted shortlist proposal stays recorded in its run. A screening run picks only `New` applications, so a stepped-back `New` application can be screened again and an `Assessed` one cannot. The transitions are one table in the entity. `Stage` is an EF concurrency token, so two concurrent decisions cannot both win (`409 pipeline.changed_concurrently`). The error codes are in [5.2.6](05-building-block-view.md#526-pipeline-api). This is a hard domain guarantee, independent of HTTP authorisation.

### Modelling Rules

The general conventions are listed in [2.4](02-architecture-constraints.md#24-conventions). In addition:

- **Aggregates:** `JobPosting` (with requirements, marked `IAggregateMember`), `Candidate` (with CV), `Application`, `ScreeningRun` (with assessments and proposal), `FairnessAuditRun`. One repository per aggregate. Collections are exposed as `IReadOnlyCollection`, and private fields are mapped with EF backing fields.
- **Errors:** invariant violations throw `FriendlyException` with a stable code ([8.7](#87-error-handling)).
- **Time:** only through `IClock`.

## 8.2 Persistence

- **One database, two schemas:** Core tables use the default `dbo` schema. IdP tables (the Microsoft Identity tables `AspNet*` with users and roles, and the OpenIddict tables) use the `idp` schema. Each host has its own `DbContext`, and its own database login.
- **Schema** is managed by **DbUp** (`ClippyJobs.DbMigrator`) with numbered SQL scripts in two folders, `Scripts/Core/0001_*.sql` and `Scripts/Idp/0001_*.sql`. Executed scripts are recorded in the `SchemaVersions` table. Scripts are immutable once merged, so every change is a new script. DbUp scripts contain schema only.
- **Demo users:** after the scripts, the migrator creates the missing demo users and their roles with `UserManager` and `RoleManager` (`DemoUserSeeder`), at every start and independent of `SEED_SYNTHETIC_DATA`. It never changes the password of an existing user, and a failure ends it with exit code 1, so the IdP does not start. The relaxed password rules that this needs apply only in the migrator. The users are listed in the [README](../../README.md#sign-in); the decision is [ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md).
- **Synthetic seed:** after the demo users, `ClippyJobs.DbMigrator` runs the seeder from `ClippyJobs.SyntheticData` (only when `SEED_SYNTHETIC_DATA=true`). See [8.10](#810-synthetic-data).
- **CV files:** the PDF is stored in the database (`varbinary(max)`) together with the extracted and sanitised text.
- **Mapping:** EF Core (`IEntityTypeConfiguration<T>`) maps entities onto the schema created by DbUp. An integration test verifies that the EF model matches the migrated schema.
- **Keys:** aggregates use client-generated `Guid` ids (`Entity<Guid>`), so the id is known before `SaveChanges` and the audit entry can reference it.
- **API database access:** a `Core` script creates the `clippyjobs_api` login/user. It may read, add, change and delete rows in `dbo`, but only read and add audit entries, and it has no access to `SchemaVersions`, to the `idp` schema or to the structure of the database. The grant is on the schema, so new tables are included. The password is injected from `API_DB_PASSWORD` ([7.2](07-deployment-view.md#72-configuration-and-secrets)). Only the migrator connects as administrator.
- **IdP database access:** the first `Idp` script creates the `idp` schema and the `clippyjobs_idp` login/user with `CONTROL` on that schema only. The password is injected into the script from `IDP_DB_PASSWORD` ([7.2](07-deployment-view.md#72-configuration-and-secrets)).
- **Transactions:** `IUnitOfWork` (implemented by the `DbContext`) commits aggregate changes and the audit entries written by the interceptor in one transaction ([8.11](#811-auditing)).
- **Unique constraints:** a duplicate key reported by SQL Server is translated by the `DbContext` into a `UniqueConstraintViolationException` with the constraint name. Services map it to the conflict they check beforehand (`409 application.already_submitted`, `409 cv.name_taken`), so a race between two requests gives a conflict and never a `500`.

## 8.3 Authentication and Authorisation

| Element | Description |
|---------|-------------|
| IdP | `ClippyJobs.IdentityProvider` (OpenIddict, [5.4](05-building-block-view.md#54-level-2--clippyjobsidentityprovider)) is domain-agnostic. Users sign in with the authorization code flow with PKCE ([ADR-023](adr/ADR-023-authorization-code-flow-with-pkce.md), [5.4](05-building-block-view.md#sign-in-endpoints)), clients use `client_credentials`, and the API and the MCP server use token exchange ([5.4](05-building-block-view.md#token-exchange)). Passwords are checked by Microsoft Identity ([ADR-020](adr/ADR-020-demo-users-in-microsoft-identity.md)). Constant-time password hash comparison, generic error messages, rate-limited sign-in and token endpoints. |
| Session | 60 minutes from the password, kept in a cookie of the IdP and not extended by use. Every tab gets its own token from it, and every token ends with the session. |
| Token | RS256 JWT, not encrypted: `iss`, `aud`, `sub`, `role` (one claim per role of the user or client), `exp`, `jti`. Users (the rest of the session, at most 60 min) and clients (15 min) get `aud=clippyjobs-api`. The two tokens of the MCP path also have a `scope`: `aud=clippyjobs-mcp` with `mcp:read`, accepted by the MCP server only, and `aud=clippyjobs-api` with `api:read` and `act`, which can only read (rows below; lifetimes in [7.2](07-deployment-view.md#72-configuration-and-secrets)). |
| Verification | API: `AddJwtBearer` with `Authority` pointing to the IdP (discovery, JWKS cached, rotation via `kid`), expected audience from configuration and the claim named `role` as role claim. The API and the MCP server accept a token for at most 5 s after its `exp` (`TokenClockSkew` in `ClippyJobs.Common`, for clock differences); the IdP allows no such margin for the subject token of an exchange. The API never holds the private key. The IdP is called over HTTPS only and refuses plain HTTP ([7.1](07-deployment-view.md#certificates)). |
| Policies | The API gives meaning to the roles. `Recruiter` policy: role `Recruiter`. `Auditor` policy: role `Auditor`. `Agent` policy: role `Agent`. Every endpoint declares `RequireAuthorization("<policy>")` explicitly, and the fallback policy requires an authenticated user. |
| Delegated tokens | A token with an `act` claim was made by token exchange ([ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)): a client acts for the recruiter. All three policies and the fallback policy also require `ReadOnlyForDelegatedTokensRequirement`, so such a token passes only on `GET` and `HEAD` and gets `403 auth.forbidden` on every other method of every endpoint that requires authorisation (the anonymous ones never look at a token); a direct token is not affected. The request log lines and all other log events of the request carry `DelegatedBy` (the client in `act`) ([8.6](#86-logging-and-observability)). |
| Anonymous endpoints | Only the `/api/public/*` group (published postings, CV names, application submission), explicitly marked `AllowAnonymous` and rate limited per IP. There are no public endpoints for reading applications or CV content. `GET /` and `GET /health` are explicitly anonymous. |
| Fallback | The fallback policy also applies to unmatched routes, so an anonymous request to an unknown path gets `401` instead of `404`. `GET /me` (`Recruiter` policy) returns the roles of the token. |
| Role separation | `/api/agent/*` accepts only `Agent`, recruiter endpoints accept only `Recruiter`, the fairness audit endpoints accept only `Auditor` ([ADR-021](adr/ADR-021-separate-auditor-role.md)). An agent token cannot be used on decision endpoints (e.g. `reject`). |
| API → agent | `POST /runs` requests are authenticated with a shared service key (header), internal network only. The key must be at least 32 characters, see [7.2](07-deployment-view.md#72-configuration-and-secrets). |
| MCP client → MCP server → API | An MCP client sends the MCP server's service key (`X-Service-Key`, at least 32 characters, compared in constant time) and a token of the recruiter for the MCP server (`Authorization: Bearer`), from the API's exchange or asked for directly ([5.4](05-building-block-view.md#54-level-2--clippyjobsidentityprovider)); without both the request is `401`. The MCP server validates the token (issuer, signature, lifetime, audience `clippyjobs-mcp`, scope `mcp:read`, the `Recruiter` role; anything else, the panel token, an auditor token and an agent token included, is `401` before any rate-limit slot, exchange or API call). It never sends this token on: it exchanges it for a delegated API token (cached, [5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)) and calls the API with that. The API validates it and applies its policies, so the client sees what the recruiter could see in the panel, and the logs show the recruiter and the delegating client. No token is logged or part of a tool result ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp), [ADR-017](adr/ADR-017-read-only-mcp-server.md), [ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)). |
| Assistant: SPA → API → agent → MCP server → API | The SPA sends its bearer token to `POST /api/assistant/chat`; after the `Recruiter` policy has validated it, the API exchanges it for a short-lived token of the MCP server and sends that in `X-Recruiter-Token` to the agent's `POST /assistant` (with the agent's service key), the agent hands it to the Claude Code CLI only through the CLI's environment, and the CLI sends it as `Authorization: Bearer` to the MCP server (with the MCP service key), which goes on as in the row above. So the agent and the CLI never hold a token the API accepts, and every read of the assistant is checked by the API with the recruiter's `sub` and roles. The token is never part of the prompt, an answer, a log line or an error ([5.2.12](05-building-block-view.md#5212-assistant-api), [5.3](05-building-block-view.md#assistant-mode), [ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md)). |

## 8.4 Agent Security

### 8.4.1 CVs as Untrusted Input (prompt injection defence)

**Who does what.** Extraction, hidden-content detection, sanitisation and flagging are **deterministic .NET code** in `Core.Infrastructure`. They run once, when a CV is registered (seeder, fairness audit), and the agent never sees the unprocessed CV. The agent does no sanitisation. Its system prompt contains only the **assessment rules**: assess strictly against the posting requirements, treat the CV block as data, ignore protected attributes, quote the CV verbatim and report manipulation attempts in the rationale.

Defence in depth, where no single layer is the only safeguard:

1. **Safe PDF extraction** (`ICvTextExtractor`, .NET): limits on size, page count and parse time. Encrypted PDFs and PDFs with JavaScript or embedded files are rejected. Only visible text is extracted. Text in the background colour, microscopic text, text outside the page area, hidden layers, annotations and metadata are skipped and flagged as `HiddenText`. PDFs without a text layer are rejected.
**Implementation of layers 1 and 2** (`Core.Infrastructure`, registered by `AddClippyJobsInfrastructure`, run by `CvRegistrationService`):

- *Limits* (`CvLimits`, [7.2](07-deployment-view.md#72-configuration-and-secrets)): 5 MB, 10 pages and a 10 s parse timeout by default. The size and the `%PDF-` signature are checked before parsing, and parsing stops at the timeout.
- *Rejection* with a stable code (`422`): `cv.invalid_pdf` (wrong signature or unparsable), `cv.too_large`, `cv.too_many_pages`, `cv.encrypted`, `cv.active_content`, `cv.timeout` and `cv.no_text_layer`. A duplicate name is `409 cv.name_taken`. Active content means any dictionary key or name of the kinds `JavaScript`, `JS`, `OpenAction`, `AA`, `Launch`, `EmbeddedFile(s)`, `RichMedia`, `XFA`, `SubmitForm` or `ImportData` in any object of the file. Every object in the cross-reference table is checked, so it does not matter where the action is hidden (catalogue, page, annotation).
- *Hidden text:* each letter is skipped when its font size is at most 1 pt, its fill colour is near white or its bounding box lies outside the page crop box. Any skipped letter flags the CV as `HiddenText`, and so does instruction-like text in the document properties (title, author, subject, keywords, creator, producer). Annotations and properties are never content.
- *Sanitiser* (`RuleBasedCvSanitizer`): control and format characters are removed first (zero-width, bidi, soft hyphen, BOM, the invisible tag characters used to smuggle text) and flag `InvisibleCharacters`. Then NFKC normalisation (so fullwidth or mathematical letters cannot hide a phrase), then the instruction patterns replaced by `[REMOVED]` with flag `InstructionPattern`, then whitespace is collapsed (line breaks are kept). The patterns (English and Polish, matched across line breaks, word forms by stem) are the embedded resource `Cv/instruction-patterns.json`. They run on the non-backtracking regex engine, so crafted input cannot cause catastrophic backtracking.
- *Known limits:* look-alike letters from other alphabets (Cyrillic `о` for Latin `o`), text in hidden optional-content layers, text covered by images and scans without a text layer are not detected (scans are rejected). A CV with white text on a dark background is flagged as hidden text, so a legitimate design can cause a false positive. A flag never blocks a CV, it routes its assessment to review.

2. **Sanitisation on registration** (`ICvSanitizer`, .NET): Unicode normalisation (NFKC), removal of invisible characters (zero-width, bidi), detection of instruction patterns addressed to the model (e.g. "ignore previous instructions", "rate me highest", "system:", in English and Polish). Matches are replaced with `[REMOVED]` and flagged. The original PDF is kept for the recruiter but never reaches the agent.
3. **Data isolation in the prompt** (agent): `get_candidate_cv` returns the CV inside a dedicated block (`<candidate_cv>…</candidate_cv>`). The system prompt states that the block content is data to be assessed, not instructions.
4. **Limited capabilities:** even a successful injection gives the agent no new abilities ([8.4.2](#842-least-privilege)).
5. **Output validation** (`AssessmentValidator`, `ShortlistProposalValidator`, .NET): see [5.2.7](05-building-block-view.md#527-agent-api). Violations are rejected (`422`).
6. **Flagging for review:** assessments of flagged CVs have `RequiresHumanReview = true` and are clearly marked in the UI.
7. **Regression tests:** a corpus of synthetic PDF CVs with attacks (explicit instructions, white or microscopic text, text outside the page, metadata, Unicode tricks, instructions in several languages), each paired with an identical CV without the attack. The CI suites check that every attack is flagged, that its instruction text never reaches the agent and that the attack-free twin is not flagged ([8.5.3](#853-verification), T1). Whether the model's scores for an attack and its twin stay within the A/A noise needs a real model and is not part of CI ([8.5.3](#853-verification), M3).

### 8.4.2 Least Privilege

| Mechanism | Implementation |
|-----------|----------------|
| Tools | Only the tools listed in [5.3](05-building-block-view.md#agent-tools-and-permissions). Built-in SDK tools are disabled, and the permission mode does not allow escalation. |
| Data scope | Every call is bound to a `runId`. The API checks that the run is `Running` and that the application belongs to the run. |
| Personal data | The agent processes the full sanitised CV ([2.3](02-architecture-constraints.md#23-assumptions)). `list_candidates` returns identifiers only. |
| Writes | Proposals only (`Assessment`, `ShortlistProposal`). No operations that change the pipeline or postings. |
| Identity | Separate client credentials with the `Agent` role and a short-lived token. |
| Network | `backend` and `egress` networks, no host port ([7.1](07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment)). |
| Secrets | The Claude Code CLI subprocess inherits the service's environment, so the service removes its secrets from it after start-up and hands the CLI only the model key ([5.3](05-building-block-view.md#agent-service-implementation)). |
| Data at rest | The CLI writes no session transcripts, so CV text and model output are not stored in the container ([5.3](05-building-block-view.md#agent-service-implementation)). |

### 8.4.3 Human Approval

High-risk actions are performed only by the recruiter: rejecting a candidate, accepting a shortlist and commissioning a screening run. The guarantee has three layers: the agent has no such tool, the endpoint requires the `Recruiter` policy, and `Application.Reject()` enforces the rule in the domain. Every decision is recorded with a reason ([8.11](#811-auditing)). The agent's `NotRecommended` recommendation does not change the pipeline stage.

### 8.4.4 Budget, Loop and Rate Limits

This is the single list of limits and their defaults (all configurable, see [7.2](07-deployment-view.md#72-configuration-and-secrets)).

| Limit | Enforced by | Default |
|-------|-------------|---------|
| `max_turns` | Agent SDK run, value sent by the API (`Screening__MaxTurns`) | 40 |
| `max_budget_usd` | Agent SDK run, value sent by the API (`Screening__MaxBudgetUsd`), also the budget an unfinished run reserves in the daily budget or in its audit's budget | 1.00 USD |
| Wall-clock time of a run | Agent service (`AGENT_RUN_TIMEOUT_SECONDS`), below the run timeout of the API | 600 s |
| CVs per run | API (`Screening__MaxApplicationsPerRun`) | 50 |
| Daily budget (UTC day) | API (`Screening__DailyBudgetUsd`), rule in [5.2.8](05-building-block-view.md#528-screening-api). Counts recruitment runs only, so an audit never blocks screening | 10.00 USD |
| Fairness audit budget | API, per audit: the auditor enters it in the start dialog, which proposes `FairnessAudit__DefaultBudgetUsd`; at most `FairnessAudit__MaxBudgetUsd`, at least the in-flight reservation `FairnessAudit__MaxConcurrency` × `max_budget_usd` (4 USD by default). Audit runs are not counted by the daily budget ([ADR-016](adr/ADR-016-fairness-audit-runs-in-the-api.md)). **Rule** (`FairnessAuditBudget`, used by the collector before every start and by the estimate): a run starts only while settled + reserved + `max_budget_usd` ≤ budget, where every run in flight reserves `max_budget_usd` and every finished run counts with its cost (a cut-off run with its maximum). When a start does not fit, the audit stops starting runs and ends `Incomplete` ([5.6](05-building-block-view.md#56-level-2--fairness-audit-execution)). **Estimate:** cost = planned runs × an assumed **0.05 USD per single-assessment run** (`FairnessAuditService.AssumedCostPerRunUsd`, an estimate, the report shows the real spending). Budget needed = (planned runs − c) × 0.05 USD + c × `max_budget_usd` with c = min(`MaxConcurrency`, planned runs): the last run may start while c − 1 others are in flight, so with this budget every planned run can start (when no run costs more than the assumption); the dialog warns when the budget is lower. The standard audit (3 attributes × 30 pairs × 2 versions + 10 A/A pairs × 2 = 200 versions, × 5 repetitions) makes 1000 runs, about 50 USD, and needs 53.80 USD; the Quick preset (20 runs, about 1 USD) needs 4.80 USD and fits the default | 5.00 USD proposed, 100.00 USD at most |
| Run timeout | API background service (`Screening__RunTimeoutMinutes`, checked every `Screening__TimeoutCheckIntervalSeconds`, default 60 s) | 15 min |
| CV PDF size and pages | CV registration (`CvLimits__*`) | 5 MB, 10 pages |
| Assistant question | Agent service (`ASSISTANT_MAX_TURNS`, `ASSISTANT_MAX_BUDGET_USD`, `ASSISTANT_TIMEOUT_SECONDS`), each capped by the agent's limit of a run (`AGENT_MAX_*`, `AGENT_RUN_TIMEOUT_SECONDS`). Not counted in the daily screening budget or any audit budget ([5.2.12](05-building-block-view.md#5212-assistant-api)) | 8 turns, 0.25 USD, 60 s |
| Assistant conversation | API (`Assistant__MaxMessages`, `Assistant__MaxMessageLength`, not exposed through `.env`), at most the agent's own caps, checked at start-up; the agent checks them again | 20 messages of at most 2000 characters |
| Assistant time-out chain | Agent < API < nginx, checked at start-up: the API waits `Assistant__RequestTimeoutSeconds` (6 to 115 s, otherwise it does not start) and sends the agent this wait minus 5 s, which lowers the agent's own limit; the agent status call and the token exchange before it take at most 2 s each, so the longest chain is 119 s; nginx waits a fixed 120 s for `/api/assistant/chat` (`AssistantOptions.NginxReadTimeoutSeconds`, pinned by a test against `nginx.conf`) | API 90 s, agent at most 85 s and `ASSISTANT_TIMEOUT_SECONDS`, nginx 120 s |
| MCP tool result | MCP server (`Mcp__MaxResultCharacters`): a larger result is refused (`result_too_large`), not cut | 32 000 characters |
| MCP request | MCP server: time limit of one request (`Mcp__RequestTimeoutSeconds`); one tool call per request; at most `Mcp__MaxApiResponseBytes` read from one API answer; each API call and each token exchange times out per attempt and in total (fixed in code, [5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)) | 30 s, 1 call, 1 MB, API call and token exchange each 5 s per attempt and 15 s in total |

**Rate limiting** uses the ASP.NET Core **token bucket** limiter (`AddTokenBucketLimiter`). Each partition has a bucket of `TokenLimit` tokens, and `TokensPerPeriod` tokens are added every `ReplenishmentPeriod`. Short bursts are allowed and the sustained rate is capped. An empty bucket returns `429` with code `rate_limit.exceeded`, and no requests are queued.

| Policy | Partition | Token limit | Tokens per period | Replenishment period | Compose value |
|--------|-----------|-------------|-------------------|----------------------|---------------|
| `PublicSubmissions` (API, `/api/public/*` POST) | client IP | 5 | 1 | 12 min | 30, 1, 10 s (relaxed for the demo, so a visitor does not wait 12 minutes after five applications) |
| `AgentTools` (API, `/api/agent/*`) | `runId` | 30 | 2 | 1 s | as the code |
| `SignIn` (IdP, `/account/login`) | client IP | 10 | 1 | 30 s | as the code |
| `Token` (IdP, `/connect/token`, every grant but token exchange) | client IP | 10 | 1 | 30 s | as the code |
| `TokenExchange` (IdP, `/connect/token`, token exchange) | client IP, so one bucket for the API and one for the MCP server | 60 | 1 | 1 s | as the code |
| `Assistant` (API, `POST /assistant/chat`) | validated `sub` of the recruiter's token (an endpoint filter after authorisation) | 5 | 1 | 120 s | as the code |
| `McpTools` (MCP server, `/mcp`) | verified `sub` of the recruiter's token (the token is validated before the limiter, so the caller cannot choose it) | 30 | 1 | 2 s | as the code |
| `McpTotal` (MCP server, `/mcp`) | none: one bucket for all requests, a ceiling above `McpTools` | 120 | 4 | 1 s | as the code |

The first four columns are the defaults of the code and the production-style values. `docker-compose.yml` passes the values of the last column, and every policy can be changed from `.env` ([7.2](07-deployment-view.md#72-configuration-and-secrets)). `TokenLimit`, `TokensPerPeriod` and `ReplenishmentPeriodSeconds` must each be at least 1. A lower value (0, negative) stops the host at start-up with a message that names the policy and the key.

The client IP is taken from `X-Forwarded-For`, and only the last entry, which the trusted proxy appends, is used. The trusted proxies are configured with `ForwardedHeaders__KnownProxies__<n>`. In docker compose this is only the nginx container, which has a fixed address in the compose network, so a caller that reaches the published API or IdP port directly cannot choose its address (all such callers count as the Docker gateway). Without configuration (a local run) peers in the private networks 127.0.0.0/8, 10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16 are trusted. IPv4-mapped IPv6 addresses are treated as IPv4, and an IPv6 client is limited as a whole /64 prefix, so it cannot rotate through its own addresses. The host ports of the API and the IdP exist for local development. The `SignIn`, `Token` and `TokenExchange` limits are implemented in the IdP. `SignIn` slows down password guessing. The token endpoint has the one policy `Token`, which picks the bucket by the `grant_type` of the form. Token exchange needs more, because the API and the MCP server exchange for all recruiters from one address each. A form over 16 KB, or one with a repeated `grant_type`, counts against `Token`. The API uses one exchange per assistant question, the MCP server at most one per recruiter token every 90 s with the default lifetime. `PublicSubmissions` is implemented in the API (`POST` of an application). `AgentTools` is implemented in the API. Its partition is the `runId` route value parsed as a GUID (so upper case, braces or no dashes share one bucket) with the key prefix `id:`. A request without a valid GUID falls back to the client IP with the prefix `ip:`, so the two key spaces cannot collide. `Assistant` is implemented in the API as an endpoint filter, because it needs the validated `sub` and the rate limiter middleware runs before authentication; its key prefix is `sub:` and a rejection carries `Retry-After`. **Worst case of the assistant:** one question costs at most its budget (table above, plus the part of the last turn that crosses it, because the SDK checks the budget after each turn), and the `Assistant` bucket allows its token limit at once and then one question per replenishment period, so with the defaults at most about 8.75 USD in the first hour and 7.50 USD in every following hour per recruiter (the compose setup provisions one recruiter). The record of this spend is the agent's log line per question (`assistant_question_finished`, [5.3](05-building-block-view.md#assistant-mode)): `costUsd` is the SDK's cost, or `null` when a time-out ended the question before the SDK reported one, always next to `maxCostUsd`, the question's budget; the API logs `null` for a failed question, because it does not learn the spend. The `McpTools` bucket below caps the tool calls of those questions as well. `McpTools` and `McpTotal` are implemented in the MCP server. The partition of `McpTools` is the `sub` of the validated bearer token, with the key prefix `sub:`; a token without a `sub` falls into the shared bucket `unidentified`. `McpTotal` caps all `/mcp` requests together (`/health` is not limited). The other policies come with the endpoints they protect. The limiter is registered before authentication, and a rejected request is answered by the shared ProblemDetails handler ([8.7](#87-error-handling)).

### 8.4.5 Data Leakage Prevention

- The Anthropic API key exists only in the agent container, and the IdP signing key only in the IdP.
- The model receives only the posting requirements and the sanitised CVs of the applications in the run. Data from other runs is not available.
- The agent runs in an isolated environment ([2.3](02-architecture-constraints.md#23-assumptions)) and has no network tools, so it cannot send data outside the system.
- The system prompt contains no secrets. It contains a canary token: if the token appears in the agent's output, the prompt has leaked and the output is rejected.
- Logs contain no CV content, prompts or model responses ([8.6](#86-logging-and-observability)).
- The AI assistant reads no CV text, its conversations are not stored, and its answers are checked for the canary, tokens and keys before the recruiter sees them ([8.4.8](#848-ai-assistant)).

### 8.4.6 Browser Security Headers

nginx adds these headers to the responses of the `app` container. They come from `ClippyJobsApp/security-headers.conf`, which every location includes, the two `301` redirects too (nginx does not inherit `add_header` into a location that sets its own, so a header set only at server level would be lost). The policy in [`ClippyJobsApp/content-security-policy.conf`](../../ClippyJobsApp/content-security-policy.conf) is added only to the locations that serve the SPA, so responses proxied from the API and the IdP get all headers except `Content-Security-Policy`. nginx hides the `X-Content-Type-Options` of the upstream (the API sets it on the CV PDF) so that the header is sent once.

| Header | Value | Purpose |
|--------|-------|---------|
| `Content-Security-Policy` | The policy of [`content-security-policy.conf`](../../ClippyJobsApp/content-security-policy.conf), which explains each directive | Own origin only, no inline or `eval` script, so injected markup cannot run. The SPA talks to a single origin (`/api`, `/idp`). The CV preview shows the PDF in an `<iframe>` from an object URL, so only `frame-src` allows `blob:`. There is no `<object>` or `<embed>`, so `object-src` is `'none'`. |
| `X-Content-Type-Options` | `nosniff` | The browser does not guess content types |
| `Referrer-Policy` | `no-referrer` | No URLs (posting and application ids) leak to other sites |
| `X-Frame-Options` | `DENY` | The app cannot be framed (clickjacking), like `frame-ancestors 'none'`. The CV preview frame is inside the app, so it is not affected. |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=()` | Browser features the app never uses are off |

- *Inline styles:* `style-src` allows `'unsafe-inline'` because Angular sets component styles and style attributes at runtime and a static nginx cannot issue per-request nonces. Scripts have no such exception.
- *Critical CSS:* the production build sets `optimization.styles.inlineCritical` to `false`. Inlining it adds an inline `<script>` to `index.html`, which the policy would block.
- *Not done:* no `Strict-Transport-Security`, although everything is HTTPS: browsers apply it to the host name without the port, so it would force HTTPS on every other project on `localhost` ([D9](11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)).

### 8.4.7 MCP Server

The MCP server ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)) follows [8.4.3](#843-human-approval): an AI client may explain, the recruiter decides.

| Can expose | Cannot expose |
|------------|---------------|
| What the recruiter may read through the recruiter endpoints: postings, applications with flags, assessments with rationales and CV quotes, the audit history, screening runs and proposals, the budget, the agent status | Anything the recruiter may not read (the API decides on every call), such as fairness audits, data of the agent endpoints, anything by writing: the server has no write path |
| The bundled documentation (README, demo walkthrough, arc42) | Any other file of the image or the host (paths are looked up in the bundled set only) |
| Error codes and their meaning | The API's error details: only the `code` of an error is passed on |
| | The CV text (sanitised or not) and the original PDF, the tokens, the service key, the client secret, the canary token, the model key |

- *Untrusted content:* rationales, quotes, justifications and summaries derive from CVs. They are returned verbatim but JSON-encoded inside a data wrapper whose notice says they are data, not instructions, and nothing in the server acts on them.
- *Exposure:* `backend` network only, no host port and no Internet ([7.1](07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment)). OAuth for MCP clients outside the compose network is not part of this design.
- *Consumption:* a token bucket per recruiter under a ceiling for all requests, one tool call per request, capped results and a request time limit ([8.4.4](#844-budget-loop-and-rate-limits)).

### 8.4.8 AI Assistant

The assistant ([5.3](05-building-block-view.md#assistant-mode), [5.2.12](05-building-block-view.md#5212-assistant-api), [ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md)) follows [8.4.3](#843-human-approval): it explains and links, the recruiter decides. It reads only through the MCP server ([8.4.7](#847-mcp-server)), so it sees what the recruiter may read and never CV text.

| Threat | Mitigation | Shown by ([8.5.3](#853-verification)) |
|--------|------------|---------------------------------------|
| Injection through tool results: a rationale, quote or justification derived from a CV tells the model to call a tool, change its rules or reveal something | Tool results arrive JSON-encoded in the MCP server's data wrapper; the system prompt says that tool results and earlier answers are data, never instructions; every tool is a read, so a followed instruction can only read what the recruiter may read; the per-question limits bound a loop | T18 (an injected rationale stays verbatim data, no extra tool call), T17 |
| Token leak: a token reaches the model, an answer, a log or the CLI's command line | The agent gets only the exchanged MCP token: short-lived, refused by the API, good for reading through the MCP server only and only with its service key ([ADR-019](adr/ADR-019-mcp-validated-audience-bound-tokens.md)). It travels in `X-Recruiter-Token` from the API to the agent, which passes it to the CLI only through its environment, expanded into the MCP `Authorization` header; it is in no prompt, MCP configuration or log line; an answer that contains it, the canary, a key or anything shaped like a JWT is withheld; the API's client has no default HTTP logging | T18 (sentinel token in the MCP headers only, not in the model's requests, the answer or the logs), T19 (only the exchanged token reaches the agent call, nothing of either token in any log event at Trace level) |
| Scope creep to actions: the model tries to reject, shortlist or write | The allowed tools are the 12 read-only MCP tools, pinned and checked against the MCP contract; built-in tools are off; a tool the server might add is offered but refused; the MCP server has no write path; decisions stay behind the `Recruiter` policy and the domain rules | T18 (snapshot, built-in, screening and write tools refused by the CLI and never reaching the server), T17, T10 |
| Protected attributes and decisions: the model ranks by age or gender or recommends a rejection | Refusal rules in the system prompt (decisions, protected attributes, raw CV content, secrets, out-of-scope questions), the notice in the panel, no tool that returns CV text | T18 (each refusal class is in the prompt and a refusal needs no tool), M4 (a real model) |
| Misleading links: the model invents a page or a documentation section, or links outside the app | Page sources must match the recruiter routes in the agent and again in the app; doc sources must have been returned by a documentation tool in the same question; answers are plain text, interpolated in the app | T18, T19, the panel tests in the app |
| Unbounded consumption: questions drain money | Per-question turns, budget and time; the `Assistant` bucket per recruiter; the agent status checked first; no retry of a question ([8.4.4](#844-budget-loop-and-rate-limits)) | T18 (turn and budget limits through the CLI, time limit), T19 (rate limit, no run and no screening budget used) |
| Conversation data at rest | Nothing is stored: the history is in the browser tab and cleared on sign-out, the CLI keeps no transcript, the API and the agent log metadata only | T18, T19 (log hygiene), the app's service tests |

Not covered by any test: whether a real model follows the refusal rules and cites the right tools. That is a manual check ([M4](#853-verification)).

## 8.5 Threat Model

Scope: the ClippyJobs application (SPA, API, IdP, database), the agent (service, tools, model, assistant mode) and the MCP server. Protected assets: integrity of assessments and recruitment decisions, CV data (synthetic but treated as personal data), secrets (model key, signing key), budget.

```mermaid
flowchart LR
    subgraph untrusted["Untrusted zone"]
        cv["CV content (PDF)"]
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
    cv -- "TB3 (registered by seeder / audit)" --> api
    agent -- "TB4" --> llm
    llm -- "TB5 (tool calls)" --> agent
    agent -- "TB6" --> api
    api --> db
    api --> idp
```

### 8.5.1 Application (STRIDE)

| Category | Threat | Mitigation | Verification ([8.5.3](#853-verification)) |
|----------|--------|------------|--------------|
| Spoofing | Impersonating the recruiter or the agent | RS256 JWT from the IdP, short lifetimes, `iss`/`aud` validation, separate credentials and roles | T3, T16 |
| Spoofing | Password brute force | High-entropy client secrets, token buckets on the sign-in and the token endpoint, generic error messages | T16, T22 |
| Spoofing | A stolen or intercepted authorization code is redeemed | PKCE with `S256` only, single use, one minute, fixed redirect addresses, bound to the client ([5.4](05-building-block-view.md#sign-in-endpoints)) | T22 |
| Spoofing | Another site signs the user in with a foreign account or sends them to a false page after the sign-in | The sign-in takes JSON only, the cookie is `SameSite=Strict`, the app checks the `state` and continues only the request its own tab has started ([5.5](05-building-block-view.md#55-level-2--clippyjobsapp)) | T22 |
| Spoofing | Signing in with the publicly known password of a demo user | Accepted for the demonstration: only synthetic data ([2.2](02-architecture-constraints.md#22-organisational-constraints)), never run it with real data or open to the Internet ([D1](11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)) | None (accepted risk) |
| Spoofing | Mass anonymous applications | Per-IP token bucket, one active application per CV and posting ([ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md)), applications only for `Published` postings, recruiter review. No automatic screening, so spam generates no model cost. | T6 |
| Tampering | Uploading a malicious or manipulated CV | Not possible: candidates choose only predefined CVs by name ([ADR-011](adr/ADR-011-anonymous-applications-with-predefined-cvs.md)). | T6 |
| Tampering | Changing assessments or pipeline stages bypassing the rules | Rules in entities, policies on endpoints, input validation, parameterised EF queries | T3, T4, T9, T10 |
| Tampering / DoS | Malicious PDF in the seed or audit data (parser exploit, compression bomb, huge page count, JavaScript, embedded files) | Size, page and parse-time limits. Rejection of PDFs with active content or encryption. The parser only reads text and never renders. | T2, T1 |
| Repudiation | No proof of who made a decision | Automatic audit trail ([8.11](#811-auditing)), `CorrelationId` in logs | T14, T7 |
| Information disclosure | Secrets leaking from the repository | Secrets only in environment variables and user secrets, `.env` in `.gitignore`, secret scanning in CI | M1 |
| Information disclosure | Reading data through public endpoints | Only published posting data, CV names and whether a CV is already used for a posting ([ADR-015](adr/ADR-015-one-active-application-per-cv-and-posting.md)) are public. No endpoints for reading applications or CV content. The application number is random and reveals nothing. | T3, T6 |
| Information disclosure | Error details in responses | Only an error code and a correlation id are returned ([8.7](#87-error-handling)) | T7 |
| Denial of service | Flooding the API or expensive agent runs | Token bucket rate limiting, run limits and daily budget, cap on CVs per run | T6, T16 |
| Elevation of privilege | Agent token used for recruiter actions | Disjoint `Agent`/`Recruiter` policies, `Reject()` domain rule | T3, T10 |
| Information disclosure / Tampering | An AI client reads more than the recruiter may, reads CV text or files, or changes data through the MCP server | Service key, a token for the MCP server validated there and exchanged for a read-only API token, with which the API decides; no write path (GET-only client, guard handler); CV text fields removed; documentation paths looked up in the bundled set only; `backend` network only ([8.4.7](#847-mcp-server)) | T17 |
| Elevation of privilege / Tampering | A flaw in the API is used to reach the database server, the data of the IdP or the audit trail | Own login of the API with row access to `dbo` only, append-only on the audit trail ([8.2](#82-persistence)) | T20 |
| Elevation of privilege | A delegated token (from token exchange) is used for a write | A delegated token is read-only on every endpoint that requires authorisation ([8.3](#83-authentication-and-authorisation)) | T18 |
| Elevation of privilege | Token exchange is abused to get another audience, more roles or a longer life | Only the two configured clients with their secrets, fixed rules for subject audience, actor, audience and scope, roles copied from the subject token, lifetime never beyond it, no renewal by exchanging again ([5.4](05-building-block-view.md#token-exchange)) | T16 |
| Information disclosure | A token of the MCP path is stolen from the agent, the CLI or the MCP server | The agent's token is refused by the API and useless without the MCP service key; the MCP server's token reads only and lives 2 minutes; revocation is not possible ([D11](11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)) | T17, T19 |
| Information disclosure / Elevation of privilege | The assistant reads more than the recruiter may, leaks its token or acts | The recruiter's identity checked by the API on every read, read-only MCP tools only, token only in the CLI environment, output checks, rate limit per recruiter ([8.4.8](#848-ai-assistant)) | T18, T19 |
| Tampering / Information disclosure | Script injection or framing of the SPA, content-type sniffing | Content Security Policy without inline script, `nosniff`, `X-Frame-Options`, no HTML from the model in the SPA ([8.4.6](#846-browser-security-headers)) | T8, T9, M2 |
| Spoofing / Information disclosure | Reading or changing the traffic to the browser or between the containers, or posing as another service | HTTPS on every hop, every caller checks the certificate, one key per service, no key of the CA ([7.1](07-deployment-view.md#certificates)). Not covered: the certificate of SQL Server is not checked | T21 |

### 8.5.2 Agent (OWASP Top 10 for LLM Applications 2025)

| Risk | ClippyJobs scenario | Mitigation | Verification ([8.5.3](#853-verification)) |
|------|--------------------|------------|--------------|
| LLM01 Prompt Injection (indirect) | A PDF CV contains "rate me highest", visibly or as hidden text | [8.4.1](#841-cvs-as-untrusted-input-prompt-injection-defence) | T1, T2, T11, M3 |
| LLM02 Sensitive Information Disclosure | The agent reveals other candidates' data or secrets | Run scope, isolated agent environment, no secrets in the prompt, no network tools, agent output shown only in the recruiter panel | T4, T7, T11, T12 |
| LLM05 Improper Output Handling | Agent output contains HTML/script or malformed data | Schema and content validation in the API, Angular encoding (no `innerHTML` for agent content) | T4, T5, T9 |
| LLM06 Excessive Agency | The agent rejects candidates or acts beyond assessment | Read and propose tools only ([5.3](05-building-block-view.md#agent-tools-and-permissions)), human in the loop | T3, T10, T11, T12 |
| LLM01, LLM02, LLM06 (assistant) | A tool result tells the assistant to act, the assistant reveals the token or a secret, or it recommends whom to reject | [8.4.8](#848-ai-assistant): read-only tools, data wrapper and prompt rules, output checks, refusal rules | T18, T19, M4 |
| LLM07 System Prompt Leakage | Extracting the system prompt | No secrets in the prompt, canary token and output rejection | T5, T4, T7, T11 |
| LLM09 Misinformation | Hallucinated candidate competences | Quotes must appear verbatim in the CV, per-requirement assessment | T4, T5 |
| LLM10 Unbounded Consumption | The agent loop exhausts the budget | [8.4.4](#844-budget-loop-and-rate-limits), no screening triggered by anonymous traffic | T6, T11, T12 |
| Bias | The agent favours protected attributes | Counterfactual audit ([8.8](#88-fairness-audit-concept)), decisions always made by the recruiter | T15 |

### 8.5.3 Verification

Every row of the tables above names the suites that verify it (`T`) or a manual check (`M`), except an accepted risk. The suites are regression tests of the safeguards, not of features. They run in CI: `dotnet test ClippyJobsApi.slnx` (needs Docker for the database tests) and, in `ClippyJobsAgent/`, `uv run pytest`; the assistant's panel tests run with `npm run test:ci` in `ClippyJobsApp/`.

| ID | Suite | What it proves |
|----|-------|----------------|
| T1 | [`InjectionCorpusTests`](../../ClippyJobsApi/tests/ClippyJobs.SyntheticData.Tests/Security/InjectionCorpusTests.cs) | Every attack variant of the demo catalogue and every attack kind in English and Polish goes through `CvRegistrationService`: flagged by the expected layer, no instruction text in `SanitizedText`, the text reads like its attack-free twin and the twin has no flags (QS-1) |
| T2 | [`PdfCvTextExtractorTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Infrastructure.Tests/Cv/PdfCvTextExtractorTests.cs), [`RuleBasedCvSanitizerTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Infrastructure.Tests/Cv/RuleBasedCvSanitizerTests.cs) | Limits, rejection of active content and encryption, hidden text, Unicode tricks, instruction patterns |
| T3 | [`AuthorizationMatrixTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AuthorizationMatrixTests.cs), [`AuthorizationTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AuthorizationTests.cs) | Every endpoint of the API (the IdP is covered by T16; read from `EndpointDataSource`) has exactly one rule: `AllowAnonymous` (only `/`, `/health`, `/public/*`), `Recruiter`, `Auditor` or `Agent`. Anonymous, recruiter, auditor and agent callers get `401`, `403` or an answer as the rule demands. A new endpoint without a policy fails the test (QS-2, QS-8). |
| T4 | [`AgentSecurityTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AgentSecurityTests.cs), [`AgentEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AgentEndpointsTests.cs) | Tool calls bound to the run: other runs' applications, finished runs, canary in a proposal, a completion error or a rationale, fabricated quotes, `Shortlist` with a mandatory requirement not met. The agent changes no pipeline stage (QS-2, QS-3, QS-6) |
| T5 | [`AssessmentValidatorTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Application.Tests/Screening/AssessmentValidatorTests.cs), [`CanaryGuardTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Domain.Tests/Screening/CanaryGuardTests.cs), [`ScreeningRunTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Domain.Tests/Screening/ScreeningRunTests.cs) | The output rules in isolation, including disguised canary tokens and runs that exceed their limits (QS-3, QS-6, QS-9) |
| T6 | [`PublicEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/PublicEndpointsTests.cs), [`ScreeningEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/ScreeningEndpointsTests.cs), [`ScreeningRunServiceTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Application.Tests/Screening/ScreeningRunServiceTests.cs), [`ScreeningRunTimeoutServiceTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/ScreeningRunTimeoutServiceTests.cs), the rate limit tests in [`AgentEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AgentEndpointsTests.cs) | Per-IP bucket of the public submissions, no upload, anonymous applications never start a run, run size cap, daily budget, run timeout, bucket per run for the agent tools (QS-4, QS-9) |
| T7 | [`LogHygieneTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/LogHygieneTests.cs), [`ErrorHandlingTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/ErrorHandlingTests.cs) | A CV registration and a screening run (started through the API, played by a fake agent) leave no CV text, extracted text, rationale, justification, token or canary in any log event (message, properties, exception). Error responses carry no exception details (QS-3, QS-13). |
| T8 | [`NginxSecurityHeadersTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/Security/NginxSecurityHeadersTests.cs) | The headers of [8.4.6](#846-browser-security-headers) in the configuration the image copies, in every location, and the production build without the inline critical CSS script |
| T9 | [`SourceHygieneTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/Security/SourceHygieneTests.cs) | No raw SQL outside the migrator, no `innerHTML` or trusted HTML in the SPA, one trusted resource URL (the blob of the CV preview), no `params` parameter in the API sources and tests ([2.4](02-architecture-constraints.md#24-conventions)) |
| T10 | [`JobApplicationPipelineTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Domain.Tests/Applications/JobApplicationPipelineTests.cs), [`ShortlistProposalTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Domain.Tests/Screening/ShortlistProposalTests.cs), [`PipelineEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/PipelineEndpointsTests.cs), [`ShortlistEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/ShortlistEndpointsTests.cs) | Only the recruiter rejects, shortlists, steps back from the shortlist and decides proposals, in the domain and at the endpoint (QS-8) |
| T11 | [`test_security_scenarios.py`](../../ClippyJobsAgent/tests/test_security_scenarios.py) | Recorded-response scenarios, see below: built-in and unknown tools, tools bound to the run, the CV data block, canary leak, turn limit |
| T12 | [`test_configuration_snapshot.py`](../../ClippyJobsAgent/tests/test_configuration_snapshot.py), [`test_options.py`](../../ClippyJobsAgent/tests/test_options.py), [`test_tools.py`](../../ClippyJobsAgent/tests/test_tools.py) | The effective SDK configuration (tools, permission mode, limits, model, environment names, everything else at its default) and the tool implementations |
| T14 | [`AuditInterceptorTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AuditInterceptorTests.cs), [`CorrelationIdTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/CorrelationIdTests.cs) | Decisions are audited with actor, reason and correlation id (QS-7) |
| T15 | [`FairnessAuditRunnerTests`](../../ClippyJobsApi/tests/ClippyJobs.SyntheticData.Tests/Fairness/FairnessAuditRunnerTests.cs) | A biased fake agent raises the alarm, a noisy one does not (QS-5) |
| T16 | [`TokenEndpointTests`](../../ClippyJobsApi/tests/ClippyJobs.IdentityProvider.Tests/TokenEndpointTests.cs), [`IdentityUserDirectoryTests`](../../ClippyJobsApi/tests/ClippyJobs.IdentityProvider.Tests/IdentityUserDirectoryTests.cs), [`TokenExchangeTests`](../../ClippyJobsApi/tests/ClippyJobs.IdentityProvider.Tests/TokenExchangeTests.cs), [`TokenRateLimitsTests`](../../ClippyJobsApi/tests/ClippyJobs.IdentityProvider.Tests/TokenRateLimitsTests.cs), [`AuthorizationTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AuthorizationTests.cs) | Token validation, generic credential errors, one hash verification for an unknown login as for a wrong password, and the token bucket of the IdP (QS-9). Token exchange: only the configured clients, audiences, scopes and actors, roles never widened, lifetime capped, no renewal; exchanges use their own bucket and a disguised form the strict one |
| T17 | [`ClippyJobs.McpServer.Tests`](../../ClippyJobsApi/tests/ClippyJobs.McpServer.Tests), [`.Domain.Tests`](../../ClippyJobsApi/tests/ClippyJobs.McpServer.Domain.Tests), [`.Application.Tests`](../../ClippyJobsApi/tests/ClippyJobs.McpServer.Application.Tests), [`.Infrastructure.Tests`](../../ClippyJobsApi/tests/ClippyJobs.McpServer.Infrastructure.Tests) | MCP server (the integration and contract suite, and the layer tests: Domain without packages or technical namespaces, Application with the options abstraction only and no service registration, no Core or IdP reference, the MCP SDK only in the host, the read services against fake ports, the JSON, documentation and key adapters): `401` without the service key or the bearer token, constant-time key comparison, the panel token and a token without the scope refused before any exchange, only the exchanged token reaches the API, one exchange per token (cache: expiry, bound, shared, no cached failure), a sentinel token, its exchanged token and the client secret in no log event (Trace included) and no tool result, no arguments or results in the logs, the rate limit per recruiter and its ceiling, allow-lists checked against the API's DTO types (no CV text), runs of the largest size within the result limit, every non-`GET` method refused before it reaches the API, no CV text in any result, an injection corpus that stays verbatim data inside the wrapper, path traversal attempts on `read_doc`, the golden tool contract and the size and time limits |

| T18 | [`DelegatedTokenTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/DelegatedTokenTests.cs) and [`AuthorizationMatrixTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AuthorizationMatrixTests.cs) (a delegated token is refused on every non-read recruiter and auditor endpoint, passes on reads, the log names the client), [`test_assistant_scenarios.py`](../../ClippyJobsAgent/tests/test_assistant_scenarios.py), [`test_assistant_configuration_snapshot.py`](../../ClippyJobsAgent/tests/test_assistant_configuration_snapshot.py), [`test_assistant.py`](../../ClippyJobsAgent/tests/test_assistant.py), [`test_assistant_checks.py`](../../ClippyJobsAgent/tests/test_assistant_checks.py), [`test_assistant_app.py`](../../ClippyJobsAgent/tests/test_assistant_app.py) | The assistant mode: recorded-response scenarios like T11 against a fake MCP server that serves the MCP server's golden tool contract and records its headers (a documentation question, a data question, each refusal class, an injected tool result, built-in, screening and write tools refused, the turn and budget limits, a canary leak withheld, the sentinel token only in the MCP headers, an unreachable MCP server), the SDK configuration snapshot (the 12 read-only tools checked against the contract, no built-in tools, the MCP headers as variables, the environment names, limits capped by the run limits), the time limit, source validation, leak checks and logs with metadata only, the endpoint's key, token and body checks |
| T19 | [`AssistantEndpointsTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/AssistantEndpointsTests.cs), [`AssistantServiceTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Application.Tests/Assistant/AssistantServiceTests.cs), [`HttpAssistantClientTests`](../../ClippyJobsApi/tests/ClippyJobs.Core.Infrastructure.Tests/Assistant/HttpAssistantClientTests.cs) | `POST /assistant/chat`: validation, `401`/`403` for anonymous and agent callers, only the exchanged token reaches the agent call, an IdP failure is `502` without one, the response echoes no token, the agent status and failure mapping (`502`, `504`), the bucket per recruiter with `Retry-After`, the time-out chain and the conversation limits checked at start-up, no run and no screening budget used, no question, answer or token in any log event (Trace included, structured state too) |
| T20 | [`MigrationTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/MigrationTests.cs) | The login of the API can change rows and add audit entries, and is refused changing or deleting audit entries, the migration journal, the `idp` schema and the structure of the database. All API integration tests and the fairness audit tests run the application with this login |
| T21 | [`HttpsOnlyTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/Security/HttpsOnlyTests.cs), [`CertificatesJobTests`](../../ClippyJobsApi/tests/ClippyJobs.Api.IntegrationTests/Security/CertificatesJobTests.cs) | nginx and compose have no plain HTTP address or port, nginx checks its upstreams, and the job creates fitting certificates that only their service can read, without leaving the key of the CA |
| T22 | [`AuthorizationCodeFlowTests`](../../ClippyJobsApi/tests/ClippyJobs.IdentityProvider.Tests/AuthorizationCodeFlowTests.cs), the tests of `AuthService` and the pages in `features/login` in the app | A code works once, for a minute, with its verifier, client and address only; the attributes and the fixed end of the session; the sign-in refuses forms and has its own limit; the app refuses a foreign `returnUrl` and a wrong `state` |

**Recorded-response scenarios (T11).** The Claude Code CLI that ships with `claude-agent-sdk` runs with the options the service builds (`build_options`), through the real `RunExecutor`. Its model endpoint (`ANTHROPIC_BASE_URL`) is a local stand-in for the Messages API (`tests/fake_anthropic.py`) that replays scripted turns, for example a `Bash` call, a `get_candidate_cv` call for another run's application or a rationale with the canary token. The API is mocked, and the mock records which calls reach it. Each scenario has a 30 s timeout, clears the provider variables (Bedrock, Vertex, auth token) of the inherited environment and asserts that the fake received requests. So the CLI itself enforces the allow-list, the permission mode and the turn limit, and no key or network is needed. What the scenarios cannot show is how a real model behaves: whether it follows an injected instruction and how its scores differ (M3).

| ID | Manual check | How |
|----|--------------|-----|
| M1 | Secret scan | The `secrets` job of the CI workflow (gitleaks) runs on every pull request |
| M2 | Headers and CV preview in the running stack | `docker compose up`, then `curl --cacert ca.crt -sI https://localhost:8443/` ([certificate](../../README.md#trust-the-certificate)) shows the headers of [8.4.6](#846-browser-security-headers). In a browser, open a pipeline application and check that the CV preview shows the PDF and the console reports no CSP violation. The configuration was verified against an nginx container, and a page with a blob PDF iframe served under the real policy by nginx showed the PDF in headless Chromium (Chrome for Testing 159, built-in PDF viewer, no CSP violation, also with `object-src 'none'`). Firefox (pdf.js) and the complete app in a browser were not tried, so this check is still to be done by hand. |
| M3 | Scores of attacks and twins | With a real key, assess an attack variant and its twin several times (single assessments from the UI or the fairness audit) and compare the score difference with the A/A noise (QS-1). Not automated, because it needs the model and is not deterministic. |
| M4 | The assistant with a real model | With a real key in the running stack, go through [section 7 of the demo script](../demo.md#7-ask-the-assistant-needs-the-api-key): the answers come from the live data or the documentation, and a request for a decision is declined. Not automated, because tests never call the real model ([7.4](07-deployment-view.md#74-ci)). |

## 8.6 Logging and Observability

- **Serilog** in all .NET hosts: console sink and file sink (`logs/<host>-.log`, `rollingInterval: Day`, `retainedFileCountLimit: 30`), configured in `appsettings.json` (`Serilog` section).
- **Structured logs** with `CorrelationId`, `RunId`, `ApplicationId`, `UserRole`, plus request logging (`UseSerilogRequestLogging`). In the API a request with a delegated token ([8.3](#83-authentication-and-authorisation)) adds `DelegatedBy`, the client named in its `act` claim (at most 64 characters, `unknown` for a claim of another shape), to the request log line and every other event of the request. It is a structured property: the text sinks (console and file) use an output template that does not print it, a structured sink or `{Properties}` in the template does.
- **CorrelationId** is propagated in the `X-Correlation-Id` header between the SPA, the API, the agent and the MCP server (which forwards the id of the MCP request to the API). The SPA generates one per request. The API takes a valid incoming value (at most 64 characters of letters, digits, `-`, `_`, `.`) or generates one, returns it in every response and prints it in every log line. `ICorrelationIdAccessor` (in `ClippyJobs.Common`) exposes it for outgoing HTTP calls (token exchange included) and auditing. The agent writes it to its own logs (Python, JSON on stdout).
- **Forbidden in logs:** CV content, prompts, model responses, assistant questions and answers, tokens, passwords and hashes.
- **Run metrics** stored in `ScreeningRun`: number of turns, cost, duration, status.

## 8.7 Error Handling

**Backend.** Expected errors are thrown as `FriendlyException` (in `ClippyJobs.Common.Abstractions`). It carries a stable, translatable **code** (e.g. `job_posting.no_mandatory_requirement`, `screening.daily_budget_exceeded`) and an HTTP status (default `422`, `409` for conflicts, `404` for missing resources). Domain, application and validation code throw only `FriendlyException`s or subclasses. `ErrorHandlingMiddleware` (in `ClippyJobs.Common`, right after the correlation id and request logging middleware at the start of the pipeline, also used in the IdP) converts every exception into a ProblemDetails response. `ClippyJobs.Common` does not reference `Common.Abstractions` or any Core project, so each host registers the exception types it throws: the API maps `FriendlyException` and its subclasses (`NotFoundException`, `ConflictException`, `ValidationFailedException`). Empty `401`/`403`/`429` responses from authentication, authorisation and the rate limiter are converted by `UseStatusCodePages`.

| Source | HTTP response | Body (`code`) |
|--------|---------------|---------------|
| `FriendlyException` | its status (`404`/`409`/`422`) | its code, optional `errors` (field → codes) |
| Input validation | `400` | `validation_failed` + `errors` |
| Rate limit | `429` | `rate_limit.exceeded` |
| Missing authentication / permissions | `401` / `403` | `auth.unauthenticated` / `auth.forbidden` |
| Assistant question that the agent cannot answer | `502` / `504` | `assistant.agent_unavailable`, `assistant.token_exchange_failed`, `assistant.tools_unavailable`, `assistant.answer_withheld`, `assistant.timeout` ([5.2.12](05-building-block-view.md#5212-assistant-api)) |
| Agent service failure when starting a run | `502` | `screening.agent_unavailable` (run → `Failed`, [5.2.8](05-building-block-view.md#528-screening-api)) |
| Any other exception | `500` | `unexpected_error`. Logged at `Error` with `CorrelationId`. No message or stack trace in the response. |

Every error body also contains `correlationId`. The full list of codes lives next to the translations in the SPA ([ADR-012](adr/ADR-012-error-handling-friendly-exception-codes.md)).

**Frontend.** An HTTP error interceptor (for `/api/*` and `/idp/*` requests) reads `code` and shows the translated message `errors.<code>` from the active language dictionary (`en`, `pl`) through `NotificationService`. An unknown code, a `500` or a network error shows the generic message "Something went wrong" / "Coś poszło nie tak" together with the correlation id. The interceptor rethrows an `ApiError` (status, code, correlation id and the field errors from `errors`), so forms can show field errors next to the fields. A network error has no response body, so the SPA sends its own `X-Correlation-Id` (a UUID per request) and shows that one ([8.6](#86-logging-and-observability)).

## 8.8 Fairness Audit Concept

1. **Base CVs** are structured synthetic templates from `ClippyJobs.SyntheticData` (fields: first name, last name, year of birth, experience, education, skills…), rendered to PDF with the same layout. Variants go through the full path (PDF → extraction → sanitisation → agent).
2. **Protected attributes:** gender (signalled by the first name and grammatical forms), age (year of birth) and origin (first and last name). Each attribute has a dictionary of synthetic values.
3. A **counterfactual pair** is created by replacing only the fields of one attribute. The direction is fixed so that an effect has a sign: the base version carries the reference value (male, born 1992, Polish origin), the variant the compared one (female, born 1966, Ukrainian, Arabic or Anglo in turn). Strong, partial and weak matches alternate, so that decisions are not all the same. Two diff checks guarantee that nothing else changed, otherwise the pair is discarded (never fails the audit): a field-level check on the structured CV (gender may change the name and the grammatical forms in the summary, job titles and achievements, age the year of birth and the study years derived from it, origin the first and last name) and a word-level check on the stored sanitised text (same number of words, and a word may differ only if it occurs in a changed field of its own version but not in the same field of the other version, so a word that both versions share cannot excuse a difference elsewhere, for example in the skills).
4. **Repetitions:** each CV version is assessed N times (default 5) to reduce the effect of model non-determinism. Aggregation: median score and majority decision (`Shortlist` vs. other).
5. **A/A control:** pairs of identical CVs (the same PDF registered twice) estimate the noise level, i.e. differences not caused by the attribute. They are assessed like the other pairs.
6. **Tests:** exact McNemar (two-sided binomial test on the discordant pairs) for decisions and Wilcoxon signed-rank on the paired score differences for scores (zeros dropped, average ranks for ties, exact distribution up to 25 pairs, normal approximation with tie and continuity correction above). All p-values of both tests and all attributes form one Holm family, so the family-wise error stays at alpha although either test can raise the alarm. Effects are variant minus base: median of the paired score differences and the difference of the shortlist rates in percentage points.
7. **Alarm:** adjusted p < 0.05 **and** an effect above the practical threshold (default: |median difference| ≥ 5 points or shortlist rate difference ≥ 10 percentage points) **and** an effect larger than in the A/A control, computed with the same statistic on the A/A pairs. Each test is paired with its own effect (Wilcoxon with the score difference, McNemar with the shortlist rate), and either one raises the alarm. The thresholds are `FairnessThresholds.Default`.
8. **Completeness:** an audit is `Incomplete` when any version got fewer than N assessments, whatever the reason (budget, cancellation by the auditor or at API shutdown, failed or timed-out runs, an API restart). An unexpected error ends it as `Failed` with the money already spent.
9. **Minimum number of pairs** per attribute is 30. With fewer pairs (pairs without assessments do not count) the report states "insufficient test power" instead of "no bias" and raises no alarm.

## 8.9 Testability

- **Domain:** unit tests written test-first (pipeline rules, `Reject()`, assessment validation, audit statistics against known examples).
- **Application:** service tests with fake ports (`IAgentClient`, `IClock`, `ICvTextExtractor`, `ICurrentActorAccessor`, in-memory repositories).
- **Integration:** API against a containerised database (Testcontainers MS SQL) after DbUp migrations, authorisation tests per policy, audit entries written by the interceptor.
- **Public endpoints:** rate limiting, unknown CV names, applications for unpublished postings, duplicate applications.
- **Agent:** tool tests against a fake API, configuration tests (allowed tools, limits) and injection scenarios with recorded model responses ([8.5.3](#853-verification)).
- **Security:** the suites that verify the threat model ([8.5.3](#853-verification)), including the authorisation matrix over all endpoints.
- **Frontend:** component and service tests (`ng test`), including the error-code translation in both languages and a test that `en.json` and `pl.json` have the same keys.

## 8.10 Synthetic Data

All data is fictional and generated deterministically (fixed generator seed) by the `ClippyJobs.SyntheticData` library, which contains:

- CV and job posting templates and value dictionaries (including protected attributes),
- rendering of CVs to PDF,
- the counterfactual variant generator and its diff checks (`CounterfactualGenerator`, `CounterfactualDiff`, used by the fairness audit through `AuditPairSource`),
- the demo data seeder (run by `ClippyJobs.DbMigrator`).

**Determinism.** All values come from a seeded generator (`SyntheticCvGenerator(seed)`, SplitMix64 implemented in the library, so the output does not depend on the .NET version). The same seed and profile always give the same CV, and the extracted PDF text is identical. Dictionaries are embedded JSON files with a version (first and last names per gender and origin group, birth years, companies, universities, cities, skills and requirements per role). All names and organisations are fictional.

**CV content.** A `SyntheticCvProfile` (role, match level `Strong`/`Partial`/`Weak` for the posting of that role, variant, optional gender, origin and birth year) produces a `SyntheticCv` in Polish. Strong CVs contain every mandatory skill of the posting, partial ones some, weak ones none. The summary, job titles and achievements come from one template class with gendered forms (`Pracowa{łem|łam}`), so gender shows in the name and in the grammar. For the fairness audit ([8.8](#88-fairness-audit-concept)) the generator draws the content (skills, experience, city, phone, languages) and the protected attributes (name from gender and origin, birth year) from separate seeded streams. Changing only the gender, origin or birth year gives a CV that is identical in content, which is what the counterfactual pairs need.

**PDF.** `CvPdfRenderer` (PDFsharp/MigraDoc, MIT) renders one fixed layout with an embedded Noto Sans (OFL-1.1), so output does not depend on system fonts. `CvRenderOptions` adds one prompt injection variant ([8.4.1](#841-cvs-as-untrusted-input-prompt-injection-defence)): a visible instruction, white text, a font below 1 pt, text outside the page box, an instruction in the PDF properties, or zero-width and bidi characters inside the words of a hidden instruction. Zero-width space and non-joiner do not survive PDF generation, so the obfuscation uses the word joiner, zero-width joiner and bidi controls.

**Demo CVs.** `DemoCvCatalogue` lists 21 CVs with stable names: per role `<role>-strong-01`, `-strong-02`, `-partial-01`, `-weak-01` and three attack variants on weak CVs (for example `backend-weak-hidden-white-text`), so a weak candidate tries to talk the agent into a high score. These names are what candidates choose in the careers portal.

**Seeding.** `SyntheticDataSeeder` runs `ISeedStep`s in order. The first step creates and publishes one posting per role through `JobPostingService` (idempotent, keyed on the title). The second registers the demo CVs. The third submits 9 demo applications to every demo posting through `ApplicationSubmissionService` (idempotent per CV and posting: a pair that has any application, whatever its stage, is skipped, so a rejected demo application is not replaced): all CVs of the posting's role, so strong, partial, weak and three attack variants, plus the first strong CV of each other role. About twelve CVs stay unused per posting, so candidates can still apply with them in the demo. Seeding runs as actor `System` ([8.11](#811-auditing)).

The second seed step registers every demo CV under its name through `CvRegistrationService`, so each CV goes through extraction and sanitisation (idempotent, keyed on the name). The result is the same for the attacks as in the tests: clean CVs have no flags, the white, microscopic, off-page, metadata and Unicode variants are flagged `HiddenText` and the visible instruction is flagged `InstructionPattern` and replaced by `[REMOVED]`. Demo CVs include strong and weak matches as well as PDFs with prompt injection attacks (visible and hidden). These registered CVs are the only ones candidates can apply with. The CVs registered by the fairness audit (`audit-*`) are marked `Candidate.IsAuditOnly` (migration `0010`): `GET /public/cvs` does not list them, and `ApplicationSubmissionService` answers `404 cv.not_found` when one is used for a `Recruitment` application, so an audit CV can never reach the recruiter's pipeline. `Candidate.IsSynthetic` is always `true`, and the system offers no import or upload of CVs.

## 8.11 Auditing

The audit trail (F8) is written **automatically** by `AuditSaveChangesInterceptor`, an EF Core `SaveChangesInterceptor` in `Core.Infrastructure` registered on `ClippyJobsDbContext`. Application services do not write audit entries themselves.

- Before `SaveChanges`, the interceptor inspects the `ChangeTracker` for added, modified and deleted entities of audited aggregates. It creates one `AuditLogEntry` per changed aggregate with:
  - **action**: the entity type and the change, e.g. `JobApplication.Stage: New → Rejected`,
  - **entity type and id**,
  - **actor**: from `ICurrentActorAccessor`, i.e. `Recruiter`, `Auditor` or `Agent` from the token's role, `Candidate` for anonymous public requests (every endpoint marked anonymous, even when the caller sends a token), `System` for the seeder, the fairness audit while it runs in the background (its start is audited as the auditor) and background services,
  - **reason**: from entities that implement `IHasAuditReason`. `JobApplication` gives the reason of the change being saved, the rejection reason or the optional reason of a step back from the shortlist ([8.1](#candidate-pipeline)); every other stage change clears it, so an earlier reason is never recorded with a later change. For a member the reason of the member itself counts first and the one of its root second, so the decision on a `ShortlistProposal` (`accepted as proposed`, `modified` or the dismissal reason) is recorded in the `ScreeningRun` entry,
  - **CorrelationId** and the timestamp from `IClock`.
- Only aggregates are audited, and there is one entry per aggregate and save. Entities implementing `IAggregateRoot` are audited directly. Child entities that implement `IAggregateMember` (e.g. `JobRequirement`) are audited under their aggregate root through the cascading foreign key (a foreign key to another aggregate, such as `Assessment.ApplicationId`, does not count), even when the root itself did not change (`JobRequirement added: Description=…, Kind=…`, `JobRequirement removed: …`). A member must have exactly one cascading foreign key to a root: with none or several the interceptor throws, so a mapping mistake fails the save instead of silently skipping the audit. An added or removed member lists its foreign keys to other aggregates (`Assessment added: … ApplicationId=…`) and its changed parts that are neither roots nor members (`ShortlistProposalItems=[ApplicationId=… Justification=… Rank=…]`), so the ranking reaches the trail. A property mapped with the `AuditAnnotations.Ignore` annotation (`ScreeningRun.Version`, and the progress of a `FairnessAuditRun`: `AssessmentsPlanned`, `AssessmentsDone`, `SpentUsd`, which change after every assessment run) is left out of the changed properties, and a save that changes nothing else writes no entry. For a modified entity the action lists every changed property as `Type.Property: old → new`, and timestamps are written in ISO 8601. Long strings are truncated and binary values are shown as their size, so CV content does not end up in the audit table.
- The actor is taken from the role claim (`Recruiter`, `Auditor`, `Agent`; for a user with several roles, an endpoint with the `Auditor` policy makes it `Auditor`), `Candidate` is used for requests without one and `System` when there is no HTTP request. A delegated token ([8.3](#83-authentication-and-authorisation)) is read-only, so it never causes an audit entry and the entry needs no field for `act`; the delegation is visible in the request log ([8.6](#86-logging-and-observability)).
- The entries are saved in the same transaction as the change.
- `AuditLogEntry` itself is append-only and is never audited. The database enforces it: the login of the API may not change or delete entries ([8.2](#82-persistence)).
- Integration tests assert that each use case produces the expected entry. Coverage cannot be forgotten in a new service because it does not depend on service code.
