# 17 – Scheduling Worker

| | |
|---|---|
| **Branch** | `feature/scheduling-worker` |
| **Depends on** | 14, 16 |
| **Unlocks** | 20 |
| **arc42** | [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [6.5](../../arc42/06-runtime-view.md#65-interview-scheduling-and-reminders), [6.7](../../arc42/06-runtime-view.md#67-limits-exceeded) |

## Goal
A thin worker host periodically calls Core services: it creates interview reminders, expires past slots and times out stale agent runs. It contains no domain logic.

## Scope
- In: `ClippyJobs.Scheduling` worker, `ScreeningRunService.TimeOutStaleRunsAsync`, compose service.
- Out: new business rules.

## Recipe

### API
1. **Core:** add `ScreeningRunService.TimeOutStaleRunsAsync(clock)`: runs in `Pending`/`Running` older than `Screening:RunTimeoutMinutes` (15) → `TimeOut()`, with an audit entry by `System`. Test-first with a fake clock.
2. **Worker** `src/ClippyJobs.Scheduling` (`Microsoft.NET.Sdk.Worker`):
   - references `Core.Application` and `Core.Infrastructure`, Serilog via the task 03 extension,
   - one `BackgroundService` per job, or one host service with a job list, each using `PeriodicTimer` with a configurable interval (`Scheduling:Jobs:<Name>:IntervalSeconds`),
   - each tick creates a DI scope, calls exactly one application service method, logs the outcome and catches exceptions so one failure does not stop the worker,
   - jobs: `InterviewReminderJob` → `CreateDueRemindersAsync`, `SlotExpiryJob` → `ExpirePastSlotsAsync`, `ScreeningRunTimeoutJob` → `TimeOutStaleRunsAsync`.
3. Run safely as a single instance (document that it must not be scaled out, or use `sp_getapplock` per job).
4. Dockerfile target and compose service `scheduling` (`depends_on: migrator: service_completed_successfully`), logs volume.

## Acceptance Criteria
- [ ] With the system running, a run stuck in `Running` becomes `TimedOut` after the timeout, and the agent tool endpoints then reject calls for it.
- [ ] Reminders appear in the app for interviews within 24 h.
- [ ] Past free slots become `Expired`.
- [ ] A failing job is logged and retried on the next tick.

## Tests
- Application tests for `TimeOutStaleRunsAsync` (written first).
- Worker tests: each job calls its service once per tick (fake service, fake time provider via `TimeProvider`).
