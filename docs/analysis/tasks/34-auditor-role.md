# 34 – Auditor Role for the Fairness Audit

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/auditor-role` |
| **Depends on** | 28, 30, 33 |
| **Unlocks** | – |
| **arc42** | [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [1.3](../../arc42/01-introduction-and-goals.md#13-stakeholders), [5.2.10](../../arc42/05-building-block-view.md#5210-fairness-audit-api), [5.2.11](../../arc42/05-building-block-view.md#5211-dashboard-api), [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [5.7](../../arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.11](../../arc42/08-crosscutting-concepts.md#811-auditing), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md), [ADR-016](../../arc42/adr/ADR-016-fairness-audit-runs-in-the-api.md) |

## Goal
A new user role `Auditor` owns the fairness audit: it starts, follows, cancels and reads audits in its own area of the web app. The recruiter loses the feature completely, including the status and the reports, and concentrates on the assessments of the candidates' CVs.

## Decisions (made by the product owner, do not reopen)
- The recruiter does **not** start, cancel or see audits: no navigation item, no action on a posting, no dashboard block, no assistant answer about audit results, `403` from the API.
- The auditor does **not** work with candidates: no postings management, pipeline, CVs, screening, shortlists, dashboard or assistant, `403` from the API.

## Scope
- In: the role in the IdP configuration, an API policy, the audit actor, the endpoint move, an endpoint to choose a posting, removal of audits from the dashboard, the MCP server and the assistant, a shared sign-in page, an auditor area in the app, set-up scripts, tests, arc42, one ADR.
- Out: changes to the audit method, statistics, budget rules or execution ([5.6](../../arc42/05-building-block-view.md#56-level-2--fairness-audit-execution), [8.8](../../arc42/08-crosscutting-concepts.md#88-fairness-audit-concept)); user management; notifications about an alarm; an assistant or MCP access for the auditor; a database migration (none is needed, see step 3).

## Access after this task

| Capability | Recruiter | Auditor | Agent |
|---|---|---|---|
| `/fairness-audits/*`, `POST /job-postings/{id}/fairness-audits` | 403 | yes | 403 |
| Postings, pipeline, CVs, screening, shortlists, `/dashboard`, `/agent-status`, `/assistant/chat`, `/me` | yes | 403 | 403 |
| `/agent/*` | 403 | 403 | yes |
| MCP server (`Recruiter` role checked by `McpRequestGuard`) | yes, without audit tools | 401 | 401 |

## Background: what the code does today
Paths are relative to `ClippyJobsApi/src/` unless they start with another top-level folder.

| Place | Today | Consequence |
|---|---|---|
| `ClippyJobs.Api/Endpoints/FairnessEndpoints.cs` | All six endpoints use `MapRecruiterGroup` | Move to a new group |
| `ClippyJobs.Core.Infrastructure/Auditing/CurrentActorAccessor.cs` | Knows `Recruiter` and `Agent`; any other signed-in role falls through to `Actor.Candidate` | **Trap:** without a change, an audit started by an auditor is recorded as started by a *candidate* |
| `ClippyJobs.Core.Domain/Auditing/Actor.cs` | No `Auditor` | Add it. `AuditLog.Actor` is `NVARCHAR(20)` without a check constraint |
| `ClippyJobs.Core.Application/Dashboard/`, `DashboardReader.GetLatestAuditAsync` | `GET /dashboard` returns the latest audit with `hasAlarm` | **Leak:** hiding only the UI block still sends the result to the recruiter |
| `ClippyJobs.McpServer.*` | `list_fairness_audits` and `get_fairness_audit` call the API with the recruiter's token | They would fail with `403`; remove them |
| `ClippyJobsAgent/clippyjobs_agent/` | The two tools, two page patterns and the prompt mention audits | Remove; `assistant.md` is the assistant's prompt, `system.md` (screening) stays unchanged |
| `ClippyJobsApp/.../job-postings/list/` | The start dialog opens from a posting row | The auditor cannot open that page and `GET /job-postings` is recruiter-only, so the auditor needs another way to choose a posting (step 5) |
| `ClippyJobsApp/src/app/core/auth/auth.service.ts` | `logout()` navigates only when the URL starts with `/recruiter` | **Trap:** a sign-out or an expired token would leave the auditor on the page |
| `ClippyJobs.IdentityProvider.Application/Provisioning/IdentityProvisioningService.cs` | Upserts users by login and replaces their roles | **Trap:** the same login for both users fails on the unique index on a new database, and on an existing one takes `Recruiter` away from that user (step 1) |

The IdP is domain-agnostic ([ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md)): the new role needs configuration, no role code there.

## Recipe

### Decision record
0. New ADR-020 "Separate auditor role for the fairness audit", listed in arc42 9. Context: the recruiter uses the agent's assessments, so the same person should not control the check of that agent, spend the audit budget or need statistics. Decision: the two bullets above, one shared sign-in page, no audit data through the assistant. Rejected: a read-only report for the recruiter (distracts from assessing CVs; product owner's decision), an `Admin` role with everything (removes the separation). Consequences: (+) separation of duties, smaller recruiter UI; (−) the recruiter does not learn from the system that an alarm was raised, so the auditor must pass it on outside the system; (−) a second account to provision. Add a note to ADR-016 (its recruiter statements), ADR-017 and ADR-018 (audits among the data they expose) that ADR-020 supersedes those parts.

### Identity provider and set-up
1. **Duplicate logins.** The provisioning refuses a plan in which two users have the same login, with an error at start-up that names the setting and not the password hash. Compare logins as the database does (check the collation of `idp.Users.Login`; when in doubt ignore case). Write the test first.
2. **Configuration.** `docker-compose.yml`: `Idp__Users__1__Login: ${AUDITOR_LOGIN:?…}`, `Idp__Users__1__PasswordHash: ${AUDITOR_PASSWORD_HASH:?…}`, `Idp__Users__1__Roles__0: Auditor`, in the style of user 0. Add `AUDITOR_LOGIN`, `AUDITOR_PASSWORD_HASH` and `AUDITOR_PASSWORD` to `.env.example`. Extend `scripts/init-env.sh` **and** `scripts/init-env.ps1`: default login `auditor`, generated password, hash from the IdP image, sign-in printed at the end. `gen_hash` reads `RECRUITER_PASSWORD` directly, so make the variable a parameter instead of copying the function. Existing values are kept, as today. An existing `.env` must be completed by running the script again; say so in the README and in the pull request, because compose refuses to start without the new variables.

### API (test-first)
3. **Actor.** Add `Actor.Auditor` and map the role in `CurrentActorAccessor`. A start and a cancel are audited as `Auditor`; the background work stays `System`. Existing entries with `Recruiter` stay as they are. `JobApplication` and `ShortlistProposal` already refuse every actor but `Recruiter`; cover `Auditor` in their tests.
4. **Policy and group.** `PolicyNames.Auditor`, a policy with `RequireRole` and `ReadOnlyForDelegatedTokensRequirement` like the other two, `MapAuditorGroup` in `EndpointGroupExtensions`. Move all fairness endpoints to it. Paths, bodies and error codes stay the same. Never put two policies on one endpoint: they are combined with AND, and `EndpointPolicyAudit` rejects it.
5. **Choose a posting.** New `GET /fairness-audits/postings` (policy `Auditor`) → `200 [{ id, title, status }]`, newest first, postings in every status, because an audit may start for any of them. Add the method to `FairnessAuditQueryService`. Do not open `GET /job-postings` to the auditor.
6. **Dashboard.** Remove `fairness` from `DashboardDto`, `LatestAuditDto`, `AuditOverview` and `GetLatestAuditAsync` from the reader port and its implementation, and the tests of the block. The auditor's list page replaces it.

### MCP server and assistant
7. **MCP server.** Remove the two tools from `ToolCatalog`, `FairnessReadService` and its registration, `PairPage`, `IResponseProjector.PagePairs` with its implementation, and their tests. Update `tool-contract.json`, the tool count in `McpEndpointTests` (14 → 12) and the contract tests. The guard keeps requiring `Recruiter`.
8. **Agent service.** Remove the two tools from `assistant_options.py`, the two page patterns from `assistant_checks.py`, and the audit data and links from `prompts/assistant.md`. The documentation tools still contain the audit concept, which is public to users of the system, so the prompt says: explain what a fairness audit is from the documentation, but its status and results are only available to the auditor. Update the configuration snapshot test.

### App
Use the `frontend-design` skill ([`CLAUDE.md`](../../../CLAUDE.md#frontend)).

9. **Sign-in.** One neutral page `/login` for both roles (move `features/recruiter/login` to `features/login`); `/recruiter/login` redirects to it. After sign-in the role decides the page: `Recruiter` → `/recruiter`, `Auditor` → `/auditor`, both roles → `/recruiter`. A token with neither role is dropped and the page shows a translated message. The description on the page ("Manage postings…") must fit both roles.
10. **Guards.** Replace `recruiterGuard` by one guard factory for a role (`roleGuard(role)`), used by both areas. Not signed in → `/login`. Signed in with the other role → the user's own home page, not the login page. `logout()` opens `/login` from both areas.
11. **Auditor area** `/auditor` in `features/auditor/` with its own lazy routes and `AuditorLayoutComponent` (brand, title, language switcher, sign-out; no assistant button). Share the shell with the recruiter layout only where it avoids copied markup and styles. Move `features/recruiter/fairness/` to `features/auditor/fairness/`: list at `/auditor` (landing page), report at `/auditor/fairness-audits/:auditId`. The old `/recruiter/fairness-audits` addresses are removed without a redirect.
12. **Start an audit.** The list page gets the button "New audit". It opens the existing start dialog, extended by a required posting select (title and status, from step 5). No posting is preselected, and Start stays disabled until one is chosen. Presets, estimate, budget and confirmation do not change. After the start the report opens. Handle no postings and a failed load of the postings.
13. **Remove from the recruiter area:** the navigation item, the action column and the dialog in the postings list, the dashboard block with its model, the assistant's example question and area, the two page patterns in `assistant.models.ts`.
14. **Texts** in `en.json` and `pl.json`: the auditor area, the posting select, the sign-in changes. Remove unused keys (`recruiter.nav.fairnessAudits`, `dashboard.fairness.*`, `jobPostings.list.audit*`, the assistant ones). Rewrite texts that send the user to a page the auditor cannot open: `fairness.list.emptyText`, `whereToStart`, `postingsLink`, `toPostings`, and `errors.fairness_audit.agent_unavailable`, which points to the dashboard.

### Docs
15. arc42: 1.1 (F6, F7, F10, F11), 1.3, 3.1 and 3.2 (diagrams and tables), 5.1, 5.2.10, 5.2.11, 5.3 (assistant mode), 5.5, 5.7, 6.1, 6.5, 6.8, 7.2, 8.3, 8.4.7, 8.4.8, 8.5.3, 8.11, 9, 10.2, 11, 12. Also `README.md` (set-up, assistant, fairness audit), `docs/demo.md` (parts 5 and 7: sign in as the auditor) and `docs/analysis/README.md` (baseline, route prefixes, status). Earlier task files keep their history. At the end search for `fairness`, `recruiter/login`, `only user role`, `14` tools and `RECRUITER_LOGIN` to find what is left.

## Suggested order
Each step leaves a system that builds. Commit 1: steps 1–3. Commit 2: steps 7–8 (before the endpoints move, so no tool calls a forbidden endpoint). Commit 3: steps 4–6 with 9–14 (the API and the app must change together). Commit 4: step 15 and the ADR, or the matching docs with each commit.

## Acceptance Criteria
- [ ] The auditor signs in at `/login`, lands on the audit list, starts an audit for a chosen posting, follows it, cancels it and reads the report.
- [ ] The recruiter signs in at the same page and finds no trace of audits in the navigation, the postings list, the dashboard or the assistant panel.
- [ ] Every fairness endpoint answers `403` to a recruiter and an agent token; every recruiter endpoint answers `403` to an auditor token.
- [ ] `GET /dashboard` contains no audit data, and the MCP server lists 12 tools, none of them about audits.
- [ ] Starting and cancelling an audit is recorded with the actor `Auditor`, never `Candidate` or `Recruiter`.
- [ ] Signing out and an expired token open `/login` from both areas. A signed-in user who opens the other area lands on their own home page.
- [ ] `scripts/init-env.sh` and `.ps1` complete an existing `.env` without changing its values, and the stack starts. Two users with the same login stop the IdP with a clear error.
- [ ] Audits made before this task are still listed and readable by the auditor.
- [ ] ADR-020 exists, and arc42, README and demo match the code.

## Tests
- Domain and application: `Actor.Auditor` refused by the recruiter-only transitions, the postings query, the dashboard without audits.
- IdP: duplicate logins refused, a user provisioned with `Auditor` gets the `role` claim.
- Integration: `EndpointPolicyAudit` and `AuthorizationMatrixTests` with a fourth caller and access rule `Auditor` (update the assertions that expect the fairness endpoints under `Recruiter`, and the rule texts "exactly Recruiter or Agent"); the delegated-token test also covers the auditor endpoints; `FairnessEndpointsTests` and `FairnessAuditStartTests` with auditor tokens; the actor in the audit trail of a start and a cancel.
- MCP and agent: the tool contract, an auditor's token refused with `401`, the configuration snapshot, the audit pages refused as sources.
- Angular: role home and guards (no session, own role, other role, both, neither), the redirect of `/recruiter/login`, logout from both areas, the posting select (required, empty, failed), the auditor routes, the recruiter navigation, postings list and dashboard without audits, both translation files.
- Manual, in the running stack: sign in with both accounts and start a Quick audit. It calls the model and costs money ([8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), so ask the user before starting it.
