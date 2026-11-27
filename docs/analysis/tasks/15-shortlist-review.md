# 15 – Shortlist Review

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/shortlist-review` |
| **Depends on** | 14 |
| **Unlocks** | 17 |
| **arc42** | F4 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.4](../../arc42/06-runtime-view.md#64-recruiter-decision-shortlist-and-rejection), [ADR-007](../../arc42/adr/ADR-007-human-decides-rejection.md) |

## Goal
The recruiter reviews the agent's shortlist proposal with its justification and accepts it as is, accepts a modified version or dismisses it. Accepting shortlists the selected applications, and every decision is audited.

## Scope
- In: `ShortlistProposal` behaviour, `ShortlistReviewService`, endpoints, review UI.
- Out: rejection of non-shortlisted candidates (already available from task 11 as a separate, explicit recruiter action).

## Recipe

### API
1. **Domain (test-first):** `ShortlistProposal` (implements `IHasAuditReason`):
   - `Accept(selectedApplicationIds, runApplicationIds, actor, clock)`: the selection must be a subset of the run's applications (the proposal does not know them, so the service passes them in) and may differ from the proposal. Recruiter only. Records whether the proposal was modified, and the audit reason is "accepted as proposed" or "modified".
   - `Dismiss(actor, reason, clock)`: the reason is required.
   - Status `PendingReview → Accepted | Dismissed`. A second decision throws `ConflictException("shortlist.already_decided")`.
   - Schema: `Scripts/Core/0007_add_shortlist_decision.sql` adds `WasModified`, `DecisionReason`, `DecidedAt` and the two new statuses; `0008_add_shortlist_decision_check.sql` adds the `CK_ShortlistProposals_Decision` check for their consistency. `Status` is an EF concurrency token. The audit interceptor takes the reason from a changed member that implements `IHasAuditReason` before the one of its root ([arc42 8.11](../../arc42/08-crosscutting-concepts.md#811-auditing)). Rules, codes and audit entries: [arc42 5.2.9](../../arc42/05-building-block-view.md#529-shortlist-review-api).
2. **`ShortlistReviewService`:** `AcceptAsync(proposalId, applicationIds)` calls `Accept` and then `Application.Shortlist(Recruiter)` for each selected application. `DismissAsync(proposalId, reason)`. One transaction, with audit entries from the interceptor.
3. Applications that are not selected stay in their current stage. No automatic rejection.
4. **Endpoints** (Recruiter): `GET /shortlist-proposals/{id}`, `POST /shortlist-proposals/{id}/accept { applicationIds }`, `POST /shortlist-proposals/{id}/dismiss { reason }`.

### App
5. On the run page ([arc42 5.5](../../arc42/05-building-block-view.md#shortlist-review-ui)): a shortlist panel with ranked items, the justification per item, the summary, links to the assessment and the CV, checkboxes pre-selected according to the proposal, and the buttons "Accept selection" and "Dismiss" (reason required). All texts are translated.
6. After acceptance, the pipeline board shows the applications in `Shortlisted`.

## Acceptance Criteria
- [x] Accepting with a modified selection shortlists exactly the selected applications.
- [x] An already decided proposal cannot be decided again (409).
- [x] No application is rejected by accepting or dismissing a proposal.
- [x] Agent tokens get 403 on all review endpoints.

## Tests
- Domain tests (written first) for accept, modify and dismiss rules.
- Integration: accept and dismiss flows, audit entries, policy matrix.
- App: selection state, accept and dismiss dialogs.
