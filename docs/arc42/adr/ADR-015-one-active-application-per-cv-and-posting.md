# ADR-015: One Active Application per CV and Posting

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Candidates have no accounts ([ADR-011](ADR-011-anonymous-applications-with-predefined-cvs.md)), so the pair of CV and posting is the only handle the system has to limit duplicate applications (spam control, T6, R12). A strict `UNIQUE (CandidateId, JobPostingId)` also blocks a legitimate case: a recruiter rejects an application and the same CV should be able to apply again. The apply page also learned about a used CV only when the visitor pressed send.

## Decision
- At most one **active** application exists per CV and posting. Active means any stage except `Rejected` ([5.2.5](../05-building-block-view.md#525-public-api)). An application in `Rejected` no longer counts, so the CV can apply again and the pipeline then shows both applications as separate rows.
- The rule is enforced in the database by the filtered unique index `UX_Applications_Candidate_Posting_Active` on `(CandidateId, JobPostingId) WHERE Stage <> N'Rejected'` (migration `0011`). `ApplicationSubmissionService` checks it beforehand (`IApplicationRepository.ExistsActiveAsync`) and translates a violation caused by a race into the same `409 application.already_submitted`.
- `GET /public/cvs?jobPostingId=` marks every CV with `alreadyApplied` (an active application exists), so the apply page disables used CVs before sending.

## Consequences
- (+) A rejected candidate can try again, and the visitor sees used CVs before sending.
- (+) The race protection stays in the database, not in application code.
- (−) **Accepted demo trade-off:** the public flag reveals which fictional CV names applied to a posting. The CVs are synthetic and the endpoint is anonymous. A real system would tie the flag to the signed-in candidate.
- (−) Repeated apply and reject cycles are possible. The per-IP rate limit ([8.4.4](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) and the recruiter's own decision bound them.
