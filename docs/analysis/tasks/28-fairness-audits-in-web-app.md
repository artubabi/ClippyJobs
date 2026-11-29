# 28 – Fairness Audits from the Web App

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/fairness-audits-in-web-app` |
| **Depends on** | 23 |
| **Unlocks** | – |
| **arc42** | [5.2.10](../../arc42/05-building-block-view.md#5210-fairness-audit-api), [5.6](../../arc42/05-building-block-view.md#56-level-2--fairness-audit-execution), [6.5](../../arc42/06-runtime-view.md#65-fairness-audit-counterfactual-test), [7.1](../../arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [8.8](../../arc42/08-crosscutting-concepts.md#88-fairness-audit-concept), [8.11](../../arc42/08-crosscutting-concepts.md#811-auditing), [ADR-008](../../arc42/adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md), [ADR-016](../../arc42/adr/ADR-016-fairness-audit-runs-in-the-api.md) |

## Goal
A recruiter starts a fairness audit for a posting from the postings list in the web app, follows its progress and reads the report in the browser. The audit logic lives in Core and runs inside the API, so the console host, its Docker image and the `docker compose --profile audit` command are gone.

## Scope
- In: the audit use case in `Core.Application`, a background service in the API, start/cancel/estimate endpoints, a start dialog on the postings list, progress and cancel on the report page, a per-audit budget set in the dialog, removal of the console host, tests, arc42, one ADR.
- Out: new attributes or statistical methods, scheduling audits, resuming an interrupted audit (audits are never resumed, as today), exporting reports, a worker container.

## Background
Today the audit domain (`FairnessAuditRun`, `CounterfactualPair`, `FairnessResult`, the statistics) and the read services are in Core, and the report pages exist. The orchestration is in the console host `ClippyJobs.FairnessAudit` (about 700 lines): `AuditRequest` (options and validation), `FairnessAuditRunner`, `AuditPairBuilder` and `AssessmentCollector`, started with `docker compose --profile audit run fairness-audit --posting <id>` ([5.6](../../arc42/05-building-block-view.md#56-level-2--fairness-audit-execution)). The API only reads audits.

Two facts shape the design:
- `ClippyJobs.SyntheticData` references `Core.Application` ([5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers)), so `Core.Application` cannot reference the counterfactual generator or the CV renderer without a cycle. The pair builder is reached through a port.
- A standard audit makes about 1000 single-assessment runs and costs about 50 USD (estimate of 0.05 USD per run in 8.4.4), so a button must carry safety rails.

## Recruiter flow
1. In the postings list a posting row has the action **Fairness audit** (for every posting, whatever its status). It opens a dialog.
2. The dialog offers a preset (**Quick**, sized to fit about 5 USD, for trying the feature, and **Standard**, the default audit), the attributes to test (checkboxes), an **Advanced** section (pairs, repetitions, control pairs, seed) and the **budget in USD, default 5**.
3. The dialog shows the planned runs and the estimated cost, and warns when the budget does not cover the plan ("the audit will end Incomplete with insufficient test power"). The recruiter confirms with an explicit "this uses the model and costs up to X USD" line.
4. **Start** opens the report page. While the audit runs it shows progress (assessments done of planned, spent of budget), updates itself and offers **Cancel**. A cancelled or budget-stopped audit ends `Incomplete` with what was collected, as today.
5. The fairness list explains where to start an audit (the postings list) instead of the command line.

## Recipe

### Decision record
1. New ADR: the audit runs in the API process. Record: orchestration in `Core.Application` behind a port for pair generation, executed by a hosted background service (the pattern of `ScreeningRunTimeoutService`), one audit at a time, an interrupted audit ends `Failed`/`Incomplete` on the next start, no worker container (rejected: more infrastructure, a queue table), the console host removed (rejected: a thin CLI, two entry points), audit runs excluded from the daily screening budget and limited by their own per-audit budget (rejected: shared daily budget, a standard audit would need a daily limit of 60 USD or more). Add it to arc42 9 and note in ADR-008 that the host description is superseded.

### API (domain and application logic test-first)
2. **Port and moved logic.** In `Core.Application/Fairness`: `FairnessAuditRequest` (the options of `AuditRequest`, validation with field errors), `FairnessAuditRunner`, `AssessmentCollector`, `FairnessAuditOptions`, and the port `IAuditPairSource` (build the pairs of an audit). Implement the port in `ClippyJobs.SyntheticData` (`CounterfactualGenerator`, `CvRegistrationService`, the checks of `AuditPairBuilder`). Move the code of the console host and its tests, do not rewrite the behaviour (pair ordering, median and majority aggregation, the budget rule with reserved in-flight runs, polling of `IAuditRunReader`, dropped repetitions after `RunWaitMinutes`). The API project references `SyntheticData`; update the Dockerfile of the API (project files and restore).
3. **Service.** `FairnessAuditService` with `StartAsync(postingId, request)`, `CancelAsync(id)` and `EstimateAsync(request)`:
   - validation: attributes from `ProtectedCharacteristic`, pairs, repetitions, control pairs and budget within limits (settings below), the budget must cover the in-flight reservation (`MaxConcurrency` × `Screening:MaxBudgetUsd`), else `422 fairness_audit.invalid_request` with `errors` per field,
   - one audit at a time: `409 fairness_audit.already_running`,
   - the agent must be ready (the `AgentStatusService` of task 23): `502 fairness_audit.agent_unavailable`, like `screening.agent_unavailable`,
   - unknown posting: `404 job_posting.not_found`,
   - the audit row is created in `Running` and saved, then handed to the background service.
4. **Estimate.** `EstimateAsync` returns the planned runs (versions × repetitions), the estimated cost (planned runs × the assumed cost per run, documented once in 8.4.4), and whether the budget covers it. The UI shows this value, it does not compute its own.
5. **Background service** `FairnessAuditHostedService` (API project): takes audits from an in-memory queue (`Channel<Guid>`), runs one at a time in a new DI scope with the actor `System` ([8.11](../../arc42/08-crosscutting-concepts.md#811-auditing); the start itself is audited as the recruiter), keeps one cancellation source per running audit for `CancelAsync`, and on application shutdown cancels the audit. On start-up, audits left in `Running` by a previous process are ended: `Incomplete` when assessments exist, else `Failed` with the reason `interrupted`.
6. **Progress.** Persist progress while the audit runs (assessments done and planned, `SpentUsd`) after each finished run or every few runs, so the report and the start-up recovery have real numbers. Add the fields to the report read model (`progress`), one place in 5.2.10.
7. **Endpoints** (Recruiter group, an agent token gets `403`):
   - `POST /job-postings/{id}/fairness-audits` `{ attributes, pairs, repetitions, controlPairs, seed?, budgetUsd }` → `202 { id }`,
   - `POST /fairness-audits/estimate` with the same body, without the posting → `200`,
   - `POST /fairness-audits/{id}/cancel` → `204`, `409 fairness_audit.not_running` when it is not running,
   - the existing `GET /fairness-audits` and `GET /fairness-audits/{id}` stay and get `progress`.
   Add the new codes to both translation files.
8. **Budget rules.** Audit runs (`FairnessAudit` purpose) are no longer counted by the daily screening budget (the `DailyBudgetService` of task 23) and are limited by the budget of their audit only. Remove the audit-specific daily limit that only existed for the console host.
9. **Settings** (`.env.example`, compose, arc42 7.2, without empty values): the default budget of the dialog (`FAIRNESS_AUDIT_BUDGET_USD`, default 5.00), a hard upper limit for the budget (`FAIRNESS_AUDIT_MAX_BUDGET_USD`, default 100), and the existing `MaxConcurrency`, poll interval, run wait and consecutive-failure settings with their variables. Remove the variables only the console host used (`FAIRNESS_AUDIT_DAILY_BUDGET_USD`) and the CV-limit mapping of the `fairness-audit` service.
10. **Remove the host.** Delete `ClippyJobs.FairnessAudit` (project, tests moved in step 2), `Dockerfile.audit`, the `fairness-audit` service and the `audit` profile in `docker-compose.yml`, the solution entries and CI steps, and every mention in README, [`docs/demo.md`](../../demo.md), arc42 (5.6 is replaced by a description of the service and the hosted service, 6.5, 7.1, 7.2), tasks 16 and 18, and the analysis README layout.

### App
11. **Postings list:** the action and the start dialog of the recruiter flow above. Follow the `frontend-design` skill ([`CLAUDE.md`](../../../CLAUDE.md)). The estimate comes from the endpoint (debounced while the recruiter edits the options). Required confirmation before Start. Errors are shown by code (`already_running`, `agent_unavailable`, `invalid_request` with field messages).
12. **Report page:** progress block and Cancel while `Running` (polling every few seconds, kept and paused like the dashboard), the final report as today. A link "Audits for this posting" is optional and out of scope unless trivial.
13. **Fairness list:** replace the command-line hint by a pointer to the postings list. All texts are keys in `en.json` and `pl.json`.

### Docs
14. arc42 as listed above, plus 1 (F6 text: started from the panel), the glossary if it names the console host, and `docs/analysis/README.md` (layout, baseline).

## Acceptance Criteria
- [x] A recruiter starts an audit from a posting row in the postings list, sees progress, can cancel it and reads the finished report in the browser, without a shell. (Verified by the API end-to-end tests with a fake agent, the Angular component tests and screenshots of the built app against a mocked API; not tried against the running compose stack with a real model, which was not rebuilt in this task.)
- [x] The budget is entered in the dialog (default 5 USD), the estimate and the coverage warning match the API, and the audit never spends more than its budget.
- [x] Only one audit runs at a time, and a start is refused (with a translated message) when the agent is not ready.
- [x] Audit runs no longer count against the daily screening budget, and screening is not blocked by an audit.
- [x] An audit left `Running` by a stopped API ends `Incomplete` or `Failed` on the next start.
- [x] The console host, `Dockerfile.audit`, the compose profile and the CI steps are gone, with no stale mention in code or docs. (CI had no audit-specific steps, the project left the solution. Earlier task files keep their history with a note that points here.)
- [x] The audit results are unchanged for the same seed and agent answers (the moved logic has the same behaviour).
- [x] The new ADR exists and arc42 matches the code.

## Implementation Notes
- Ports live in `Core.Domain/Fairness` (`IAuditPairSource`), as the dependency-inversion rule of [arc42 2.4](../../arc42/02-architecture-constraints.md#24-conventions) requires; the queue is the concrete in-process `FairnessAuditDispatcher` in `Core.Application` (no port needed, the API only consumes it).
- An extra read endpoint `GET /fairness-audits/settings` gives the dialog its default budget and limits, which are settings of the API.
- The dialog preselects **Quick** (3 pairs per attribute, 1 repetition, 1 control pair: 20 runs). With the in-flight reservations of the budget rule ([8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) only about 24 runs fit the default budget of 5 USD, so Quick is that small; **Standard** is the audit of [8.8](../../arc42/08-crosscutting-concepts.md#88-fairness-audit-concept).
- `EstimateAsync` is the synchronous `Estimate`, because it needs no I/O.
- The API also receives the `CvLimits__*` mapping, because it now registers the audit CVs that the console host registered before.

## Tests
- Moved: the 20 tests of the console host (request validation, pair builder, collector, runner) run unchanged against the new types in `Core.Application.Tests` and `SyntheticData.Tests`.
- Application: start validation per field, already running, agent unavailable, unknown posting, the budget-must-cover-reservation rule, estimate arithmetic, cancel, progress persistence, start-up recovery of a `Running` audit.
- Integration: the new endpoints (success, `422`, `409`, `502`, `404`, `403` for an agent token, the authorisation matrix), an audit end to end with a fake agent client (completes, cancel gives `Incomplete`, budget stop gives `Incomplete`), audit runs not counted by the daily budget.
- Angular: the dialog (presets, attributes, advanced, budget default, estimate and warning, confirmation, error codes), the postings list action, the progress block, cancel, translations.
