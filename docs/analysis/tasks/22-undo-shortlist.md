# 22 – Undo Shortlist

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/undo-shortlist` |
| **Depends on** | 21 |
| **Unlocks** | – |
| **arc42** | [5.2.6](../../arc42/05-building-block-view.md#526-pipeline-api), [8.1](../../arc42/08-crosscutting-concepts.md#candidate-pipeline), [8.11](../../arc42/08-crosscutting-concepts.md#811-auditing) |

## Goal
A recruiter can take an application back out of `Shortlisted`. It returns to `Assessed` when the agent has assessed it, and to `New` when it was shortlisted by hand without an assessment. The pipeline shows whether an assessment exists.

## Scope
- In: the new transition, an optional reason, the "assessed" information in the pipeline, the UI action, arc42.
- Out: stepping back from `Interviewed` or `Offer`, undoing a rejection, changing the recorded decision of an accepted shortlist proposal.

## Background
The state machine only moves forward ([`JobApplication`](../../../ClippyJobsApi/src/ClippyJobs.Core.Domain/Applications/JobApplication.cs), 8.1). `New → Shortlisted` stays allowed on purpose: it keeps the recruiter able to decide when the agent is not used. Once shortlisted, the stage no longer says whether an assessment ever existed, because `Assessed` is replaced.

## Recipe

### API (domain test-first)
1. **Has assessment** is derived, not stored: an application "has an assessment" when a stored assessment of a `Recruitment` run references it. This is the same source as `latestAssessment` of task 21, so no second source of truth.
2. **Domain.** `JobApplication.Unshortlist(Actor actor, bool hasAssessment, string? reason)`: recruiter only, only from `Shortlisted`, target `Assessed` when `hasAssessment`, else `New`. Any other stage gives `pipeline.transition_not_allowed`. The transition table stays the single source for the legal transitions.
3. **Reason.** The reason is optional (max length as for the rejection reason). It is audited like the rejection reason ([8.11](../../arc42/08-crosscutting-concepts.md#811-auditing), `IHasAuditReason`): extend the audit reason of the application so it is also set for this transition, and make sure a previous rejection reason is never mixed up with it.
4. **Service and endpoint.** `POST /applications/{id}/unshortlist` `{ reason? }` → `204`. Errors: `404 pipeline.application_not_found`, `409 pipeline.transition_not_allowed`, `409 pipeline.changed_concurrently` (same concurrency token as the other moves). The service looks up `hasAssessment` and calls the domain method.
5. **Read model.** The pipeline list and the detail carry `hasAssessment` (boolean), computed in the same query as `latestAssessment`.
6. **Interaction with a screening run.** An accepted shortlist proposal stays recorded in its run. Stepping back changes only the application stage. A later screening run treats an application as eligible only when it is `New`, so a stepped-back `New` application can be screened again, an `Assessed` one cannot.

### App
7. **Card and drawer:** a badge "Assessed by agent" (from `hasAssessment`) and, in the `Shortlisted` column, the action "Back to assessed" or "Back to new" (the label follows `hasAssessment`). The action opens a small dialog with an optional reason field (same pattern as the reject dialog, reason not required).
8. **History.** The drawer history writes the step back in words, including the reason (see `audit-action.ts`).
9. Follow the `frontend-design` skill. All texts are keys in `en.json` and `pl.json`. Error codes are mapped as for the other pipeline errors.

### Docs
10. arc42 8.1 (state diagram and text), 5.2.6 (endpoint, errors, fields), the pipeline UI text in 5.5, the glossary entry for the pipeline if it lists transitions. Check [`11-candidate-pipeline.md`](11-candidate-pipeline.md) for sentences that now differ and fix them there.

## Acceptance Criteria
- [x] From `Shortlisted` the recruiter can go back: to `Assessed` with an agent assessment, to `New` without one.
- [x] No other stage can be undone, and an agent token is refused.
- [x] The optional reason and the actor appear in the audit history.
- [x] The pipeline shows whether an application has an assessment.
- [x] Two simultaneous changes never overwrite a final stage (`pipeline.changed_concurrently`).

## Tests
- Domain (test-first): both targets, every other stage refused, non-recruiter refused, reason length.
- Integration: the endpoint for both targets, audit entry with and without reason, `409`, `404`, concurrency, authorisation matrix.
- Angular: label by `hasAssessment`, dialog with an empty reason, history text, translations.
