# 14 – Screening Runs

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/screening-runs` |
| **Depends on** | 13 |
| **Unlocks** | 15, 16 |
| **arc42** | F3 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.3](../../arc42/06-runtime-view.md#63-screening-and-shortlist-proposal-main-scenario), [6.6](../../arc42/06-runtime-view.md#66-limits-exceeded), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) |

## Goal
The recruiter commissions screening of N not-yet-assessed CVs of a posting. The API creates the run within the budget, sends it to the agent and shows the progress and the assessments with evidence and flags. Stale runs are timed out by a background service in the API. This is the main end-to-end scenario.

## Scope
- In: `ScreeningRunService`, `HttpAgentClient`, daily budget, run-timeout background service, recruiter endpoints, screening UI.
- Out: accepting the shortlist (task 15).

## Recipe

### API
1. **Port** `IAgentClient.StartRunAsync(runId, mode, canaryToken, limits)` in Domain. `HttpAgentClient` in Infrastructure: typed `HttpClient` to `AgentService:BaseUrl`, header `X-Service-Key`, correlation id from `ICorrelationIdAccessor`, timeout and retry with backoff on transient errors (`Microsoft.Extensions.Http.Resilience`).
2. **`ScreeningRunService.StartAsync(postingId, count)`** (test-first with fakes):
   1. validate `1 ≤ count ≤ Screening:MaxApplicationsPerRun`, otherwise `FriendlyException("screening.invalid_count")`,
   2. check the daily budget (rule in [arc42 5.2.8](../../arc42/05-building-block-view.md#528-screening-api): unfinished and timed-out runs count at least their `MaxBudgetUsd`), otherwise `ConflictException("screening.daily_budget_exceeded")`,
   3. select the `count` oldest applications of the posting in stage `New` with purpose `Recruitment` that are not in an active run; if there are none, `FriendlyException("screening.nothing_to_screen")`, if there are fewer than `count`, `screening.invalid_count`,
   4. create the `ScreeningRun` (mode `Shortlist`, random canary token) and save,
   5. `Start()` and save, then call `IAgentClient.StartRunAsync`; on failure `Fail()` and `FriendlyException("screening.agent_unavailable", 502)`.
   Audit entries come from the interceptor. Also add `StartSingleAssessmentAsync(applicationId, purpose)` for the fairness audit (task 16), using mode `SingleAssessment`.
3. **Timeouts:** `ScreeningRunService.TimeOutStaleRunsAsync()` moves runs in `Pending`/`Running` older than `Screening:RunTimeoutMinutes` to `TimeOut()` (test-first with a fake clock). `ScreeningRunTimeoutService : BackgroundService` in `ClippyJobs.Api` calls it on a `PeriodicTimer` (interval `Screening:TimeoutCheckIntervalSeconds`, default 60) in a new DI scope, logs the outcome and catches exceptions so one failure does not stop the loop. The actor outside HTTP requests is `System`.
4. **Completion handling:** in `AgentToolService.CompleteAsync` (task 12), make sure the cost and turns are stored and that partial results are kept for `LimitExceeded`.
5. **Queries:** `ScreeningRunQueryService`: run status and progress (assessed / total), assessments with evidence joined with requirement descriptions, flags, `RequiresHumanReview`, the shortlist proposal, cost and turns.
6. **Endpoints** (Recruiter):
   - `POST /job-postings/{id}/screening-runs { count }` → `202 { runId }`,
   - `GET /job-postings/{id}/screening-runs` (history),
   - `GET /screening-runs/{runId}`,
   - `GET /job-postings/{id}/screening-eligible-count` (number of `New` applications, used by the UI).
7. **Compose:** `api` gets `AgentService__*` and `Screening__*` (arc42 7.2), including `Screening__MaxTurns` and `Screening__MaxBudgetUsd` (the limits sent with each run). Update `.env.example`.

### App
8. `features/recruiter/screening/`:
   - on the posting page (and on the screening page `/recruiter/screening`, which has a posting select): "Screen CVs" panel showing the eligible count, a number input (1 to min(eligible, maximum per run)) and a Start button,
   - run page with polling every 3 s while `Pending`/`Running` (stop on terminal status): status, progress bar, turns and cost,
   - assessment list: score, recommendation, rationale, per-requirement evidence table (requirement, level, quote), flag warning and a "requires human review" badge, link to the application detail,
   - run history per posting,
   - latest assessment summary in the pipeline list (`GET /job-postings/{id}/applications`) and the score on the cards of the pipeline board (task 11),
   - translations for all texts and the `screening.*` error codes.
9. Agent-produced text is rendered as plain text only (interpolation, never `innerHTML`).

## Acceptance Criteria
- [x] Starting a run for N applications creates a run with exactly the N oldest `New` applications.
- [x] The daily budget and the per-run maximum are enforced.
- [x] A run stuck in `Running` becomes `TimedOut` after the timeout, and the agent tool endpoints then reject calls for it.
- [x] End-to-end with a fake agent (integration test): the run completes, assessments are visible and applications move to `Assessed`.
- [ ] Manual end-to-end in compose with the real agent: demo posting → screen 5 CVs → assessments and a shortlist proposal visible in the UI.
- [x] Anonymous submissions still never create runs.

## Tests
- Application tests (test-first): selection of the oldest N, budget rule, agent failure handling, `TimeOutStaleRunsAsync` with a fake clock.
- Background service test: calls the service once per tick and survives an exception (fake `TimeProvider`).
- Integration with a fake `IAgentClient` that drives the agent endpoints with an agent token.
- App: start form limits, polling stops on terminal states, evidence table rendering, error mapping.
