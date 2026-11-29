# 18 – README and Demo

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/readme-and-demo` |
| **Depends on** | all previous tasks |
| **Unlocks** | – |
| **arc42** | [7](../../arc42/07-deployment-view.md), QS-12 in [10.2](../../arc42/10-quality-requirements.md#102-quality-scenarios) |

## Goal
A new team member can run the whole system from scratch following the README, and the main scenarios can be demonstrated in a few minutes.

## Scope
- In: README, `.env.example` review, helper scripts, demo walkthrough, final arc42 consistency check.
- Out: new features.

## Recipe
1. **README.md** (root):
   - what ClippyJobs is (two paragraphs, link to arc42),
   - prerequisites (Docker, .NET SDK from `global.json`, Node LTS, Python + uv for local development),
   - setup from scratch: copy `.env.example` to `.env`, generate a user login and password with the `Recruiter` role and the password hash (IdP helper), the agent client secret, the RS256 key, set the Anthropic API key, `docker compose up --build`,
   - URLs: careers portal, recruiter panel, API health, IdP discovery,
   - running the fairness audit (`docker compose --profile audit run fairness-audit ...`; since [task 28](28-fairness-audits-in-web-app.md) the audit is started from the recruiter panel and the README describes that),
   - running tests locally (.NET, Angular, agent),
   - links to `docs/arc42` and `docs/analysis` (do not repeat their content).
2. **Helper script** `scripts/init-env.sh` (and `.ps1`): generates the user credentials, the password hash, the client secret and the RSA key into `.env` without overwriting existing values.
3. **Demo walkthrough** `docs/demo.md`:
   1. candidate applies through `/careers` with a clean CV and with a CV containing hidden instructions (both predefined), switching the UI language,
   2. recruiter signs in, sees the flags in the pipeline,
   3. recruiter screens N CVs, reviews assessments with evidence, accepts a modified shortlist,
   4. recruiter rejects a candidate with a reason and shows the audit history,
   5. fairness audit run and report,
   6. security demos: agent token on the reject endpoint (403), rate limit (429), translated error messages.
4. **Consistency check:** walk through arc42 sections 3, 5, 6, 7 and 8 and fix any divergence from the implemented code (endpoint names, settings, limits).
5. Fresh-clone test: clone into an empty folder, follow the README literally, record the time (QS-12: ≤ 15 min).

## Acceptance Criteria
- [ ] Following the README on a clean machine results in a running system with demo data. Not verified: no cold build and no timed fresh-clone run (QS-12, recipe step 5) has been done. Only `scripts/init-env.sh` was run in a scratch copy.
- [ ] The demo walkthrough works end to end. Not verified: steps 3 and 5 need a real `ANTHROPIC_API_KEY` and were not run, the browser steps were not clicked through, and `scripts/init-env.ps1` was never run (no PowerShell available). Demo step 1 was checked against the seeder code only.
- [x] arc42 matches the code (consistency check of 7.1 against `docker-compose.yml` done after review).

## Tests
- Manual fresh-clone run, documented in the PR description.
