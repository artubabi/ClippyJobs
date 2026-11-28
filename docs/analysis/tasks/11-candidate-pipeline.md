# 11 – Candidate Pipeline

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/candidate-pipeline` |
| **Depends on** | 10 |
| **Unlocks** | 12 |
| **arc42** | F5 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [8.1 Candidate Pipeline](../../arc42/08-crosscutting-concepts.md#candidate-pipeline), [6.4](../../arc42/06-runtime-view.md#64-recruiter-decision-shortlist-and-rejection), [ADR-007](../../arc42/adr/ADR-007-human-decides-rejection.md) |

## Goal
The recruiter sees applications per posting in pipeline stages, opens the original CV, moves applications between stages and rejects them with a reason. Rejection is guaranteed to be a recruiter-only action at the domain level.

## Scope
- In: pipeline state machine on `Application`, `PipelineService`, recruiter endpoints, kanban UI, CV viewer.
- Out: `New → Assessed` triggered by the agent (task 12 calls `MarkAssessed`). The latest assessment summary in the list and the score on the cards need assessments, so they come with the screening results (task 14).

## Recipe

### API
1. **Domain (test-first)** next to `JobApplication` in `Core.Domain/Applications` (the entity and `PipelineStage` already exist from task 10):
   - `PipelineStage`: `New`, `Assessed`, `Shortlisted`, `Interviewed`, `Offer`, `Rejected`.
   - `Application` behaviour (implements `IHasAuditReason`):
     - `MarkAssessed()` (`New → Assessed`, used by the agent's assessment flow),
     - `Shortlist(actor)` (`New`/`Assessed → Shortlisted`, recruiter only),
     - `MoveTo(stage, actor)` for the forward recruiter transitions in the arc42 8.1 diagram (`Shortlisted → Interviewed`, `Interviewed → Offer`; the step back from `Shortlisted` came later with [task 22](22-undo-shortlist.md)),
     - `Reject(actor, reason)`: recruiter only, non-empty reason, from any non-terminal stage. Stores `RejectionReason`, which is also the `AuditReason` of the rejection ([arc42 8.11](../../arc42/08-crosscutting-concepts.md#811-auditing)).
     - terminal stages (`Offer`, `Rejected`) cannot change.
   - Transitions are defined in one table inside the entity, so the state diagram and the code match. Violations throw `FriendlyException` (`pipeline.transition_not_allowed`, `pipeline.reason_required`, `pipeline.reason_too_long`, `pipeline.changed_concurrently`, `pipeline.recruiter_only`).
   - Read ports `IPipelineReader` (list, detail and original CV of recruitment applications) and `IAuditTrailReader` (audit entries of one entity), implemented in Infrastructure.
   - Schema: `Scripts/Core/0005_add_application_rejection_reason.sql` adds `RejectionReason` to `Applications`.
2. **Application service** `PipelineService`: `ListByPostingAsync(postingId, stage?)` (only `Purpose = Recruitment`), `GetDetailAsync(applicationId)`, `ShortlistAsync`, `MoveAsync`, `RejectAsync(applicationId, reason)`. The actor comes from `ICurrentActorAccessor`, and the audit entries come from the interceptor.
3. **Endpoints** (Recruiter, contract and errors in [arc42 5.2.6](../../arc42/05-building-block-view.md#526-pipeline-api)):
   - `GET /job-postings/{id}/applications?stage=`: reference number, CV name, stage, submitted at, flags (the assessment summary is added in task 14),
   - `GET /applications/{id}`: detail with sanitised text, flags and audit history,
   - `GET /applications/{id}/cv`: original PDF (`application/pdf`, `Content-Disposition: inline`, `X-Content-Type-Options: nosniff`, `Cache-Control: no-store`),
   - `POST /applications/{id}/shortlist`, `POST /applications/{id}/move {stage}`, `POST /applications/{id}/reject {reason}`.

### App
4. `features/recruiter/pipeline/`:
   - posting selector and kanban board with columns per stage (counts, cards with reference number, CV name, flag badges; the score is added in task 14),
   - card actions: Shortlist, Move (e.g. "Mark as interviewed"), Reject (dialog with a required reason),
   - detail drawer: PDF preview (iframe or object with a blob URL fetched with the token), sanitised text, flags explained ("Hidden text detected", "Instruction-like text removed"), audit history.
5. Flagged CVs show a clear warning badge everywhere they appear. All texts and new error codes are translated.

## Acceptance Criteria
- [x] Domain tests cover every allowed and every forbidden transition from the arc42 state diagram.
- [x] `Reject` without a reason, or by a non-recruiter actor, throws a `FriendlyException`.
- [x] `POST /applications/{id}/reject` with an agent token returns 403.
- [x] Fairness audit applications never appear in the pipeline.
- [x] The recruiter can view the original PDF and move or reject candidates in the UI. Each action, including the rejection reason, appears in the audit history.

## Tests
- Domain transition table tests (written first).
- Integration: listing filters, PDF download headers, policy matrix for reject, audit entries created.
- App: kanban rendering by stage, reject dialog validation, flag badges.
