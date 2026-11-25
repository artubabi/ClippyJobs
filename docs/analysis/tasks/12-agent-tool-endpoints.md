# 12 – Agent Tool Endpoints

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/agent-tool-endpoints` |
| **Depends on** | 11 |
| **Unlocks** | 13 |
| **arc42** | [5.3 Agent Tools and Permissions](../../arc42/05-building-block-view.md#agent-tools-and-permissions), [8.4](../../arc42/08-crosscutting-concepts.md#84-agent-security), [ADR-003](../../arc42/adr/ADR-003-api-agent-communication-and-tool-permissions.md) |

## Goal
The API exposes the narrow, run-scoped endpoints the agent's tools call, together with the screening domain model and output validation. No agent is running yet: these endpoints are tested with an agent token in integration tests.

## Scope
- In: `ScreeningRun`, `Assessment`, `RequirementEvidence`, `ShortlistProposal`, `AssessmentValidator`, `AgentToolService`, `/agent/*` endpoints, completion endpoint, per-run rate limit.
- Out: starting runs and calling the agent service (task 14), shortlist review by the recruiter (task 15).

## API Contract

The tools and their permissions are defined in [arc42 5.3](../../arc42/05-building-block-view.md#agent-tools-and-permissions). This table only adds the HTTP shapes. Publish it as `docs/analysis/contracts/agent-tools.md` (or an OpenAPI document) in this PR, so that task 13 can start in parallel.

| Method and path (API, internal) | Request | Response |
|---------------------------------|---------|----------|
| `GET /agent/runs/{runId}/job` | – | `{ title, description, requirements: [{ id, description, kind, weight }] }` |
| `GET /agent/runs/{runId}/applications` | – | `{ applications: [{ applicationId }] }` |
| `GET /agent/runs/{runId}/applications/{applicationId}/cv` | – | `{ applicationId, cvText, flags: [..] }` (`cvText` = `SanitizedText`) |
| `POST /agent/runs/{runId}/assessments` | `{ applicationId, score, recommendation, rationale, evidence: [{ requirementId, level, cvQuote }] }` | `201` or `422` ProblemDetails with `errors` |
| `POST /agent/runs/{runId}/shortlist-proposal` | `{ items: [{ applicationId, rank, justification }], summary }` | `201` or `422` |
| `POST /agent/runs/{runId}/completion` | `{ status: Completed\|LimitExceeded\|Failed, turns, costUsd, error? }` | `204` |

## Recipe

### API
1. **Domain (test-first)** in `Core.Domain/Screening`:
   - `ScreeningRun` (aggregate root): `Id`, `JobPostingId`, `Purpose`, `Mode` (`Shortlist`/`SingleAssessment`), `RequestedCount`, `ApplicationIds` (fixed at creation), `Status` (`Pending`/`Running`/`Completed`/`LimitExceeded`/`Failed`/`TimedOut`), `MaxTurns`, `MaxBudgetUsd`, `CostUsd`, `Turns`, `CreatedAt`, `StartedAt`, `FinishedAt`, `CanaryToken`.
   - Behaviour: `Create(...)`, `Start(clock)`, `EnsureAcceptsToolCalls()` (only `Running`), `Includes(applicationId)`, `RecordAssessment(assessment)` (one per application, replacing a previous one from the same run is not allowed), `ProposeShortlist(proposal)` (only in `Shortlist` mode, every item must have an assessment), `Complete(status, turns, cost, clock)`, `Fail(error)`, `TimeOut(clock)`.
   - `Assessment`: `ApplicationId`, `Score` (0–100), `Recommendation` (`Shortlist`/`Hold`/`NotRecommended`), `Rationale`, `Evidence` (list of `RequirementEvidence`: `RequirementId`, `Level` (`Met`/`Partial`/`NotMet`), `CvQuote`), `RequiresHumanReview`.
   - `ShortlistProposal`: items, summary, `Status` (`PendingReview`), behaviour completed in task 15.
2. **`AssessmentValidator`** (Application; pure logic, test-first). Given the posting requirements, the CV `SanitizedText` and the run's canary token:
   - score in 0–100, recommendation present, rationale non-empty and length-capped,
   - every requirement of the posting has exactly one evidence entry, and no unknown requirement ids,
   - every non-empty `CvQuote` appears verbatim in `SanitizedText` (after whitespace normalisation), and `Met`/`Partial` levels require a quote,
   - consistency: `Shortlist` recommendation is impossible when a mandatory requirement is `NotMet`,
   - the canary token must not appear in any text field,
   - results in a list of field errors → `FriendlyException("assessment.invalid")` with `errors` (field → error codes).
   - `RequiresHumanReview = true` when the CV has flags.
3. **`AgentToolService`**: one method per endpoint. Every method loads the run, calls `EnsureAcceptsToolCalls()` and, where relevant, `Includes(applicationId)` (otherwise 404, so other applications are not revealed). After an accepted assessment it calls `Application.MarkAssessed()`. Audit entries with actor `Agent` come from the interceptor.
4. **Schema:** `Scripts/Core/0005_create_screening.sql`: `ScreeningRuns`, `ScreeningRunApplications`, `Assessments`, `RequirementEvidence`, `ShortlistProposals`, `ShortlistProposalItems`.
5. **Endpoints:** agent group `/agent`, policy `Agent`, token bucket policy `AgentTools` partitioned by `runId` ([arc42 8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). The CV name and the original PDF are never returned.
6. Agent token for tests: an integration-test helper issues tokens signed with the test key (task 06).

## Acceptance Criteria
- [ ] All endpoints return 403 for a recruiter token and 401 for anonymous calls.
- [ ] Calls for a run that is not `Running`, or for an application outside the run, are rejected (409 / 404).
- [ ] Assessments with fabricated quotes, missing requirements, out-of-range scores, inconsistent recommendations or the canary token are rejected with 422 and field errors.
- [ ] An accepted assessment moves the application from `New` to `Assessed` and is audited with actor `Agent`.
- [ ] The contract document is merged.

## Tests
- Domain and validator unit tests (written first), including quote matching with whitespace differences and Unicode.
- Integration: full tool sequence with an agent token on a seeded run, scope violations, policy matrix, rate limit.
