# 15 – Shortlist Review

| | |
|---|---|
| **Branch** | `feature/shortlist-review` |
| **Depends on** | 14 |
| **Unlocks** | 19 |
| **arc42** | F4 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.4](../../arc42/06-runtime-view.md#64-recruiter-decision-shortlist-and-rejection), [ADR-007](../../arc42/adr/ADR-007-human-decides-rejection.md) |

## Goal
The recruiter reviews the agent's shortlist proposal with its justification and accepts it as is, accepts a modified version or dismisses it. Accepting shortlists the selected applications, and every decision is audited.

## Scope
- In: `ShortlistProposal` behaviour, `ShortlistReviewService`, endpoints, review UI.
- Out: rejection of non-shortlisted candidates (already available from task 11 as a separate, explicit recruiter action).

## Recipe

### API
1. **Domain (test-first):** `ShortlistProposal.Accept(selectedApplicationIds, actor, clock)` (selection must be a subset of the run's applications, may differ from the proposal, recruiter only), `Dismiss(actor, reason)`, status `PendingReview → Accepted | Dismissed`, recording whether it was modified.
2. **`ShortlistReviewService`:** `AcceptAsync(proposalId, applicationIds)` calls `Accept` and then `Application.Shortlist(Recruiter)` for each selected application; `DismissAsync(proposalId, reason)`. One transaction, with audit entries that include "accepted as proposed" or "modified".
3. Not-selected applications stay in their current stage. No automatic rejection.
4. **Endpoints** (Recruiter): `GET /shortlist-proposals/{id}`, `POST /shortlist-proposals/{id}/accept { applicationIds }`, `POST /shortlist-proposals/{id}/dismiss { reason }`.

### App
5. On the run page: a shortlist panel with ranked items, justification per item, the summary, links to the assessment and the CV, checkboxes pre-selected according to the proposal, buttons "Accept selection" and "Dismiss" (reason required).
6. After acceptance, the pipeline board shows the applications in `Shortlisted`.

## Acceptance Criteria
- [ ] Accepting with a modified selection shortlists exactly the selected applications.
- [ ] An already decided proposal cannot be decided again (409).
- [ ] No application is rejected by accepting or dismissing a proposal.
- [ ] Agent tokens get 403 on all review endpoints.

## Tests
- Domain tests (written first) for accept, modify and dismiss rules.
- Integration: accept and dismiss flows, audit entries, policy matrix.
- App: selection state, accept and dismiss dialogs.
