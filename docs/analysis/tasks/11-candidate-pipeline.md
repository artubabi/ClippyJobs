# 11 – Candidate Pipeline

| | |
|---|---|
| **Branch** | `feature/candidate-pipeline` |
| **Depends on** | 09 |
| **Unlocks** | 12, 16 |
| **arc42** | F5 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [8.1 Candidate Pipeline](../../arc42/08-crosscutting-concepts.md#candidate-pipeline), [6.4](../../arc42/06-runtime-view.md#64-recruiter-decision-shortlist-and-rejection), [ADR-007](../../arc42/adr/ADR-007-human-decides-rejection.md) |

## Goal
The recruiter sees applications per posting in pipeline stages, opens the original CV, moves applications between stages and rejects them with a reason. Rejection is guaranteed to be a recruiter-only action at the domain level.

## Scope
- In: pipeline state machine on `Application`, `PipelineService`, recruiter endpoints, kanban UI, CV viewer.
- Out: `New → Assessed` triggered by the agent (task 12 calls `MarkAssessed`), interview stages driven by scheduling (task 16).

## Recipe

### API
1. **Domain (test-first)** in `Core.Domain/Pipeline`:
   - `PipelineStage`: `New`, `Assessed`, `Shortlisted`, `InterviewScheduled`, `Interviewed`, `Offer`, `Rejected`.
   - `Actor` value object (`Candidate`/`Recruiter`/`Agent`/`System`).
   - `Application` behaviour:
     - `MarkAssessed()` (`New → Assessed`, allowed for the agent's assessment flow),
     - `Shortlist(actor)` (`New`/`Assessed → Shortlisted`, recruiter only),
     - `MoveTo(stage, actor)` for recruiter transitions defined in arc42 8.1 (e.g. `Interviewed → Offer`),
     - `Reject(actor, reason)`: recruiter only, non-empty reason, from any non-terminal stage,
     - internal transitions for the interview lane: `MarkInterviewScheduled()`, `MarkInterviewCancelled()`, `MarkInterviewed()` (used in task 16),
     - terminal stages (`Offer`, `Rejected`) cannot change.
   - Transitions are defined in one table inside the entity so the state diagram and code match.
2. **Application service** `PipelineService`: `ListByPostingAsync(postingId, stage?)` (only `Purpose = Recruitment`), `GetDetailAsync(applicationId)`, `ShortlistAsync`, `MoveAsync`, `RejectAsync(applicationId, reason)`. Each change writes an audit entry with actor `Recruiter` and the reason.
3. **Endpoints** (Recruiter):
   - `GET /job-postings/{id}/applications?stage=`: reference number, e-mail, stage, submitted at, flags, latest assessment summary when available,
   - `GET /applications/{id}`: detail with sanitised text, flags and audit history,
   - `GET /applications/{id}/cv`: original PDF (`application/pdf`, `Content-Disposition: inline`, `X-Content-Type-Options: nosniff`),
   - `POST /applications/{id}/shortlist`, `POST /applications/{id}/move {stage}`, `POST /applications/{id}/reject {reason}`.

### App
4. `features/recruiter/pipeline/`:
   - posting selector and kanban board with columns per stage (counts, cards with reference number, e-mail, flag badges, score once available),
   - card actions: Shortlist, Move, Reject (dialog with a required reason),
   - detail drawer: PDF preview (iframe or object with a blob URL fetched with the token), sanitised text, flags explained ("Hidden text detected", "Instruction-like text removed"), audit history.
5. Flagged CVs show a clear warning badge everywhere they appear.

## Acceptance Criteria
- [ ] Domain tests cover every allowed and every forbidden transition from the arc42 state diagram.
- [ ] `Reject` without a reason, or by a non-recruiter actor, throws a domain exception.
- [ ] `POST /applications/{id}/reject` with an agent token returns 403.
- [ ] Fairness audit applications never appear in the pipeline.
- [ ] The recruiter can view the original PDF and move or reject candidates in the UI. Each action appears in the audit history.

## Tests
- Domain transition table tests (written first).
- Integration: listing filters, PDF download headers, policy matrix for reject, audit entries created.
- App: kanban rendering by stage, reject dialog validation, flag badges.
