# 16 – Interview Scheduling

| | |
|---|---|
| **Branch** | `feature/interview-scheduling` |
| **Depends on** | 11 |
| **Unlocks** | 17 |
| **arc42** | F6 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.5](../../arc42/06-runtime-view.md#65-interview-scheduling-and-reminders), [5.2.1](../../arc42/05-building-block-view.md#521-domain-modules) |

## Goal
The recruiter defines interview slots and schedules, reschedules, cancels and completes interviews with shortlisted candidates, without conflicts. The pipeline stage follows the interview state.

## Scope
- In: `InterviewSlot`, `Interview`, `InterviewReminder`, `InterviewSchedulingService`, `InterviewReminderService` (logic only), endpoints, calendar UI.
- Out: the periodic job that triggers reminders and expiry (task 17). Contacting candidates stays outside the system.

## Recipe

### API
1. **Domain (test-first)** in `Core.Domain/Interviews`:
   - `InterviewSlot` (aggregate root): `Start`, `End` (end after start, 15–240 min, in the future when created), `Status` (`Free`/`Reserved`/`Expired`), `Reserve()`, `Release()`, `Expire(clock)` (only `Free` slots in the past).
   - Slot creation rejects overlaps with existing non-expired slots (checked in the service through the repository, with a domain method `OverlapsWith(other)`).
   - `Interview` (aggregate root): `ApplicationId`, `SlotId`, `Status` (`Scheduled`/`Cancelled`/`Completed`), `Notes`. `Schedule(application, slot)` requires the application in `Shortlisted` and the slot `Free`, `Reschedule(newSlot)`, `Cancel(reason)`, `Complete(notes)`.
   - Effects on the application: schedule → `MarkInterviewScheduled()`, cancel → `MarkInterviewCancelled()` (back to `Shortlisted`), complete → `MarkInterviewed()`.
   - `InterviewReminder`: `InterviewId`, `DueAt`, `CreatedAt`, `Dismissed`.
2. **Services:**
   - `InterviewSchedulingService`: `CreateSlotsAsync`, `DeleteSlotAsync` (only `Free`), `ScheduleAsync`, `RescheduleAsync`, `CancelAsync`, `CompleteAsync`, `ExpirePastSlotsAsync(clock)`.
   - `InterviewReminderService`: `CreateDueRemindersAsync(clock)` creates one reminder per scheduled interview starting within 24 h (idempotent), `ListActiveAsync`, `DismissAsync`.
   - Audit entries for every change.
3. **Schema:** `Scripts/0005_create_interviews.sql` with `InterviewSlots`, `Interviews` (unique active interview per slot), `InterviewReminders`.
4. **Endpoints** (Recruiter): `GET/POST /interview-slots`, `DELETE /interview-slots/{id}`, `GET /interviews?from=&to=`, `POST /applications/{id}/interviews { slotId }`, `POST /interviews/{id}/reschedule { slotId }`, `POST /interviews/{id}/cancel { reason }`, `POST /interviews/{id}/complete { notes }`, `GET /reminders`, `POST /reminders/{id}/dismiss`.
5. All times are stored in UTC and returned as ISO 8601 with offset.

### App
6. `features/recruiter/interviews/`:
   - week view calendar (custom grid, no heavy dependency required) showing free slots and interviews,
   - create slots (single slot or a repeated block, e.g. 9:00–12:00 in 60-minute slots),
   - schedule dialog from a shortlisted card in the pipeline or from a free slot (only shortlisted applications selectable),
   - reschedule, cancel (reason) and complete (notes) actions,
   - reminders indicator in the recruiter layout header with a dropdown list,
   - display in the browser's local time zone.

## Acceptance Criteria
- [ ] Overlapping slots and double-booking are rejected.
- [ ] Only shortlisted applications can be scheduled, and the pipeline stage follows the interview lifecycle.
- [ ] Cancelling frees the slot and returns the application to `Shortlisted`.
- [ ] `CreateDueRemindersAsync` called twice creates no duplicates.

## Tests
- Domain tests (written first): slot validation, overlap, scheduling rules, lifecycle effects on the application.
- Integration: endpoints, policy matrix, unique constraints.
- App: calendar rendering, schedule dialog filtering, time zone formatting.
