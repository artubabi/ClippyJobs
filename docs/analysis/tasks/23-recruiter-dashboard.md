# 23 – Recruiter Dashboard

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/recruiter-dashboard` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [1](../../arc42/01-introduction-and-goals.md), [5.2](../../arc42/05-building-block-view.md#52-level-2--clippyjobsapi), [5.3](../../arc42/05-building-block-view.md#agent-service-implementation), [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) |

## Goal
The landing page of the recruiter panel (`/recruiter`) shows the most important information of the other pages and what needs the recruiter's attention. It replaces the "Coming soon" placeholder that task 05 left there.

## Scope
- In: a summary endpoint, the dashboard page, an agent status relay, the agent status chip also on the screening panel, removal of the placeholder.
- Out: charts, per-user settings, notifications, editing anything from the dashboard.

## Background
`recruiter.routes.ts` maps `''` to `PlaceholderPageComponent` with the text "Postings, candidates and screening results will come together here" ([task 05](05-app-shell-routing.md)). No arc42 section describes the page. The agent already answers `GET /health` with `{"status":"ok","model":"unconfigured"}` when it has no key ([5.3](../../arc42/05-building-block-view.md#agent-service-implementation)), but only the internal network can reach it.

## Recipe

### Decision record and requirements
1. Add the dashboard to arc42 1 as a use case of the recruiter (overview and attention list) and describe the page in 5.5. No ADR needed, nothing in it contradicts an existing decision.

### API
2. **Summary endpoint** `GET /dashboard` in the `Recruiter` group, one call, counts and short lists only (no CV content and no personal data, so the response is cheap and safe to cache for a few seconds):
   - `attention`: number of applications waiting for screening (stage `New`, recruitment, not in an unfinished run), shortlist proposals pending a decision, runs that ended `Failed`, `TimedOut` or `LimitExceeded` and are not yet looked at (define "looked at" simply: the last 7 days), each item with the target route,
   - `pipeline`: per non-draft posting the count per stage,
   - `postings`: counts by status (`Draft`, `Published`, `Closed`),
   - `recentRuns`: the last five runs (status, assessed and total count, cost, date, id),
   - `budget`: spent today (UTC) and the daily limit, computed with the rule of 5.2.8 (extract it from `ScreeningRunService`, do not duplicate it),
   - `fairness`: the latest audit (`id`, date, status, alarm indicator) or `null`,
   - `agent`: see below.
3. **Agent status.** A new `IAgentClient` method (`GetStatusAsync`) calls `GET {AgentService:BaseUrl}/health` with a short timeout (about 2 s, no retry, so a stopped agent cannot slow the dashboard) and maps the answer to `ready`, `not_configured` (answer with `model: unconfigured`) or `unreachable` (connection failure, timeout, unexpected answer). The status never contains a key or any agent detail beyond these three values. `GET /health` of the agent is anonymous and internal, so no token is sent. Log unreachable at warning level without a stack trace on every call.
4. **Authorisation.** Recruiter policy only. An agent token gets `403`. Add the endpoint to the authorisation matrix test.

### App
5. **Dashboard page** at `/recruiter`, wide layout. "Needs your attention" is first and each item links to its page (pipeline filtered by posting, run page, shortlist panel). Below: pipeline overview, postings, recent runs, budget (a bar, with text for the value), latest fairness result, agent status chip with an explanation (for `not_configured`: screening is refused until a model key is set, with a pointer to the README section; for `unreachable`: the agent container is not running). Status and verdicts are conveyed by text, not by colour alone (as in the fairness report).
6. **Screening panel.** Show the same agent status chip next to the Start button and disable Start with the reason when the status is `not_configured` or `unreachable`. The existing error handling for `screening.agent_unavailable` stays as the safety net.
7. Load once on entry and refresh every 30 seconds while the tab is visible. A failed refresh keeps the last data and shows an inline hint, no toast spam.
8. Remove `PlaceholderPageComponent` and `placeholders.dashboard` if nothing else uses them (the placeholder for job postings is already gone). Follow the `frontend-design` skill. All texts are keys in `en.json` and `pl.json`.

### Docs
9. 5.2 (new endpoint and the agent status relay), 5.5 (dashboard and the chip on the screening panel), 7.2 (the API calls `agent:8080/health`), 03 context if the API → agent interface list needs the new call, the task 05 line about the placeholder, the baseline table and the [demo](../../demo.md) (start the demo on the dashboard).

## Acceptance Criteria
- [ ] `/recruiter` shows the attention list, pipeline counts, recent runs, today's budget, the latest audit result and the agent status.
- [ ] Without `ANTHROPIC_API_KEY` the dashboard says that screening is unavailable and why, and the screening panel disables Start with the same reason.
- [ ] A stopped agent shows `unreachable` within about two seconds and never makes the dashboard fail.
- [ ] No personal data, key or CV content is returned by the endpoint.
- [ ] The placeholder is gone and arc42 describes the page.

## Tests
- Integration: the endpoint with empty data and with data in every block, daily budget equal to the screening rule, agent status for the three cases (fake agent that answers ready, unconfigured and refuses connections or times out), `403` for an agent token and `401` without a token.
- Unit: mapping of the agent answer to the status.
- Angular: each block with data and empty, the status chip texts, the disabled Start button, the refresh behaviour, translations.
