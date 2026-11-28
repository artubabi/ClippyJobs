# 21 – Assessment in the Application Drawer

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/assessment-in-drawer` |
| **Depends on** | 18 |
| **Unlocks** | 22 |
| **arc42** | [5.2.6](../../arc42/05-building-block-view.md#526-pipeline-api), [5.2.8](../../arc42/05-building-block-view.md#528-screening-api), [8.4](../../arc42/08-crosscutting-concepts.md#84-security-concept-llm-and-agent) |

## Goal
A recruiter who opens an application in the pipeline sees the agent's **latest** full assessment next to the CV (score, recommendation, rationale, flags and evidence), and can open its screening run.

## Scope
- In: the assessment in the application detail (API and drawer), a link to the run, the "not assessed yet" state.
- Out: a history of older assessments (only the latest is shown), starting a screening run from the board (screening stays on the screening page and the posting editor).

## Background
The pipeline card shows score, recommendation and the "needs human review" badge (`latestAssessment` in [`PipelineService`](../../../ClippyJobsApi/src/ClippyJobs.Core.Application/Pipeline/PipelineService.cs)). The drawer shows the PDF, the sanitised text, the flags and the history, but not the rationale or the evidence. Those exist only on the run page, so the recruiter sees a score and has to find the right run to learn why.

## Recipe

### API
1. **Read model.** Extend the application detail read model and DTO with `assessment`: `null` or the latest assessment of a `Recruitment` run of this application, with the same fields and shape as an assessment in the run response of 5.2.8 (`score`, `recommendation`, `rationale`, `requiresHumanReview`, CV `flags`, `evidence`, plus `screeningRunId`). Reuse the DTO and the query of the run response. "Latest" means the same selection as `latestAssessment` of the list ([`PipelineReader`](../../../ClippyJobsApi/src/ClippyJobs.Core.Infrastructure/Persistence/PipelineReader.cs)), so card and drawer never disagree. Only the detail endpoint carries it, the list stays light.
2. **Endpoint.** `GET /applications/{id}` returns it (no new route). Document the field in arc42 5.2.6.

### App
3. **Drawer section** "Agent assessment" in `application-drawer`: reuse the `assessment-card` component of the screening feature (move it to `shared/` or export it, do not copy it). Show a link "Open screening run" to `/recruiter/screening/runs/:runId`.
4. **No assessment:** a clear "Not assessed yet" state. It names the places where screening is started (posting editor and screening page) and does not offer a start button.
5. **Safety.** Every agent-written text (rationale, quotes) is rendered with interpolation, never as HTML (8.4, same rule as the run page).
6. **Design.** Follow the `frontend-design` skill (project rule in [`CLAUDE.md`](../../../CLAUDE.md)). All texts are translation keys in `en.json` and `pl.json`.
7. After a decision (shortlist, reject, move) the open drawer reloads, so the assessment stays in sync.

### Docs
8. arc42 5.2.6 (detail fields) and the pipeline UI text in 5.5 (drawer). Update the [demo](../../demo.md) step that reads assessments, so it also shows the drawer.

## Acceptance Criteria
- [x] The drawer of an assessed application shows score, recommendation, rationale, flags and the evidence table of the latest assessment, and links to its run.
- [x] Card and drawer always show the same score.
- [x] An application without assessment shows "Not assessed yet".
- [x] The agent text is never rendered as HTML.
- [x] Applications of other purposes (`FairnessAudit`) stay `404`.

## Tests
- Integration: detail endpoint with no assessment, with one assessment, and with assessments from two runs (newest returned), `404` for an audit application, `403` for an agent token (authorisation matrix).
- Angular: drawer with and without assessment, the link target, translations, the interpolation check (a rationale containing HTML stays text).
