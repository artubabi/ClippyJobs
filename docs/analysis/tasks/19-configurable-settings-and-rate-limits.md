# 19 – Configurable Settings and Rate Limits

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/configurable-settings` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits) |

## Goal
Every setting that can be tuned is visible in `.env.example`, and the rate limits, which are too strict for a demo (after five applications a visitor waits 12 minutes for the next one), can be changed without touching code.

> **Note:** the `fairness-audit` service and its variables `FAIRNESS_AUDIT_DAILY_BUDGET_USD` and `FairnessAudit__BudgetUsd` were removed by [task 28](28-fairness-audits-in-web-app.md); the audit settings now belong to `api` ([arc42 7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets)).

## Scope
- In: pass the rate-limit, fairness-audit and CV settings through `docker-compose.yml`, list **every** optional setting in `.env.example`, update arc42.
- Out: changing the code defaults of any limit, new limits, a UI for settings.

## Background
The API already reads `RateLimiting:<Policy>:*` and `CvLimits:*`, and the audit host reads `FairnessAudit:*` ([`RateLimitingExtensions.cs`](../../../ClippyJobsApi/src/ClippyJobs.Common/RateLimiting/RateLimitingExtensions.cs)). Compose does not pass them on, and `.env.example` lists the other optional settings only as a sentence. A user does not learn that they exist.

## Recipe
1. **Compose.** Map new `.env` variables to the configuration keys, each with a `${VAR:-default}` fallback (an empty value counts as unset, so the .NET binder never receives an empty number):
   - `api`: `RateLimiting__PublicSubmissions__*` and `RateLimiting__AgentTools__*`,
   - `idp`: `RateLimiting__Token__*`,
   - `fairness-audit`: `FairnessAudit__PollIntervalSeconds`, `FairnessAudit__RunWaitMinutes`, `FairnessAudit__MaxConsecutiveStartFailures` and `CvLimits__*`,
   - `migrator`: `CvLimits__*`.
   Variable names: `RATE_LIMIT_<POLICY>_BURST`, `_REFILL`, `_PERIOD_SECONDS` (policies `PUBLIC`, `TOKEN`, `AGENT_TOOLS`), `FAIRNESS_AUDIT_POLL_INTERVAL_SECONDS`, `FAIRNESS_AUDIT_RUN_WAIT_MINUTES`, `FAIRNESS_AUDIT_MAX_CONSECUTIVE_START_FAILURES`, `CV_MAX_SIZE_MB`, `CV_MAX_PAGES`, `CV_PARSE_TIMEOUT_SECONDS`.
2. **Demo default for the public limit.** The compose fallback of `PublicSubmissions` is relaxed for the demo environment (burst 30, one token every 10 s). The code defaults and the production-style values stay as in 8.4.4. The table there gets a column for the compose value, so both are documented in one place.
3. **`.env.example`.** List every optional variable as a commented line with its default (`# KEY=default`), grouped (agent, screening, rate limits, fairness audit, CV limits). A header explains how to enable one (remove `# `), that an empty value falls back to the default and that `docker compose up -d <service>` is needed afterwards (a plain `restart` keeps the old environment). Link to 7.2 and 8.4.4 for the meaning instead of repeating it.
4. **arc42.** 7.2 lists the new variables next to the configuration keys they set. The 8.4.4 table shows the compose value of the public limit. Check README ("What needs an Anthropic API key" and the setup section) and [`docs/demo.md`](../../demo.md) (rate-limit step) for statements that are now different.
5. **Verification.** `docker compose config -q` for the default case and for a case with every variable set. Start the stack and check that 30 applications in a row are accepted and that a limit set to 1 gives `429 rate_limit.exceeded`.

6. **Validation.** `RateLimitingExtensions.ReadSettings` rejects a bucket value below 1 at start-up (rule in 8.4.4).

## Acceptance Criteria
- [x] Every optional setting of 7.2 appears in `.env.example` with its default.
- [x] The three rate-limit policies, the audit settings and the CV limits can be changed from `.env` only.
- [x] With an untouched `.env` the stack starts and behaves as before, except for the relaxed public limit.
- [x] No empty value is passed to a numeric setting.
- [x] arc42 7.2, 8.4.4, the README and the demo agree.

## Tests
- Integration test: the API honours `RateLimiting:PublicSubmissions:TokenLimit` from configuration (extend the existing public-endpoint rate-limit test).
- Unit tests (`ClippyJobs.Common.Tests`): a value below 1 fails and names the policy and the key.
- Integration test: the refill comes from configuration (a period of one second refills the bucket again).
- Manual: the compose checks of step 5 (documented in the PR description).
