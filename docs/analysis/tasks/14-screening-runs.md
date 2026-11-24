# 14 – Screening Runs

| | |
|---|---|
| **Branch** | `feature/screening-runs` |
| **Depends on** | 13 |
| **Unlocks** | 15, 17, 18 |
| **arc42** | F3 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.3](../../arc42/06-runtime-view.md#63-screening-and-shortlist-proposal-main-scenario), [6.7](../../arc42/06-runtime-view.md#67-limits-exceeded), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-and-loop-limits) |

## Goal
The recruiter commissions screening of N not-yet-assessed CVs of a posting. The API creates the run within the budget, sends it to the agent and shows the progress and the assessments with evidence and flags. This is the main end-to-end scenario.

## Scope
- In: `ScreeningRunService`, `HttpAgentClient`, daily budget, recruiter endpoints, screening UI.
- Out: accepting the shortlist (task 15), timeouts (task 17).

## Recipe

### API
1. **Port** `IAgentClient.StartRunAsync(runId, mode, canaryToken, limits)` in Domain. `HttpAgentClient` in Infrastructure: typed `HttpClient` to `AgentService:BaseUrl`, header `X-Service-Key`, correlation id from `ICorrelationIdAccessor`, timeout and retry with backoff on transient errors (`Microsoft.Extensions.Http.Resilience`).
2. **`ScreeningRunService.StartAsync(postingId, count)`** (test-first with fakes):
   1. validate `1 ≤ count ≤ Screening:MaxApplicationsPerRun` (50),
   2. check the daily budget: the sum of `CostUsd` of today's runs plus the new run's `MaxBudgetUsd` must not exceed `Screening:DailyBudgetUsd`, otherwise `DomainConflictException("screening.daily_budget_exceeded")`,
   3. select the `count` oldest applications of the posting in stage `New` with purpose `Recruitment`; if none, 422,
   4. create the `ScreeningRun` (mode `Shortlist`, random canary token) and save,
   5. call `IAgentClient.StartRunAsync`; on success `Start()`, on failure `Fail()` and return 502,
   6. audit entry with actor `Recruiter`.
   Also `StartSingleAssessmentAsync(applicationId, purpose)` for the fairness audit (task 18), using mode `SingleAssessment`.
3. **Completion handling:** in `AgentToolService.CompleteAsync` (task 12) make sure the cost and turns are stored and that partial results are kept for `LimitExceeded`.
4. **Queries:** `ScreeningRunQueryService`: run status and progress (assessed / total), assessments with evidence joined with requirement descriptions, flags, `RequiresHumanReview`, the shortlist proposal, cost and turns.
5. **Endpoints** (Recruiter):
   - `POST /job-postings/{id}/screening-runs { count }` → `202 { runId }`,
   - `GET /job-postings/{id}/screening-runs` (history),
   - `GET /screening-runs/{runId}`,
   - `GET /job-postings/{id}/screening-eligible-count` (number of `New` applications, used by the UI).
6. **Compose:** `api` gets `AgentService__BaseUrl`, `AgentService__ApiKey`, `Screening__DailyBudgetUsd`, `Screening__MaxApplicationsPerRun`. Update `.env.example`.

### App
7. `features/recruiter/screening/`:
   - on the posting page: "Screen CVs" panel showing the eligible count, a number input (1 to min(eligible, 50)) and a Start button,
   - run page with polling every 3 s while `Pending`/`Running` (stop on terminal status): status, progress bar, turns and cost,
   - assessment list: score, recommendation, rationale, per-requirement evidence table (requirement, level, quote), flag warning and a "requires human review" badge, link to the application detail,
   - run history per posting,
   - error messages for budget exceeded (409), agent unavailable (502) and nothing to screen (422).
8. Agent-produced text is rendered as plain text only (interpolation, never `innerHTML`).

## Acceptance Criteria
- [ ] Starting a run for N applications creates a run with exactly the N oldest `New` applications.
- [ ] The daily budget and the per-run maximum are enforced.
- [ ] End-to-end with a fake agent (integration test): the run completes, assessments are visible and applications move to `Assessed`.
- [ ] Manual end-to-end in compose with the real agent: demo posting → screen 5 CVs → assessments and a shortlist proposal visible in the UI.
- [ ] Anonymous submissions still never create runs.

## Tests
- Application tests (test-first): selection of the oldest N, budget rule, agent failure handling.
- Integration with a fake `IAgentClient` that drives the agent endpoints with an agent token.
- App: start form limits, polling stops on terminal states, evidence table rendering, error mapping.
