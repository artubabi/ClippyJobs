# 16 – Fairness Audit

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/fairness-audit` |
| **Depends on** | 14 (and 08) |
| **Unlocks** | 18 |
| **arc42** | F6 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.5](../../arc42/06-runtime-view.md#65-fairness-audit-counterfactual-test), [8.8](../../arc42/08-crosscutting-concepts.md#88-fairness-audit-concept), [ADR-008](../../arc42/adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) |

## Goal
A console application builds counterfactual CV pairs that differ only in one protected attribute, has the agent assess every version several times, compares the decisions statistically against an A/A noise baseline and stores a report that the recruiter can read in the app.

> **Superseded in part:** the console host and its compose profile were replaced by audits started from the web app and run inside the API ([task 28](28-fairness-audits-in-web-app.md), [ADR-016](../../arc42/adr/ADR-016-fairness-audit-runs-in-the-api.md)). The recipe below records the original delivery.

## Scope
- In: statistics library (test-first), pair generation, audit orchestration, domain entities, report endpoints and UI, compose profile.
- Out: changes to the agent itself.

## Recipe

### API
1. **Statistics (test-first, pure C#)** in `Core.Domain/Fairness` (`FairnessStatistics`, because `Conclude()` uses them):
   - exact McNemar test: two-sided binomial test on discordant pairs `b` and `c` (`p = min(1, 2 · P(X ≤ min(b,c)))`, `X ~ Bin(b+c, 0.5)`),
   - Wilcoxon signed-rank test on paired score differences: drop zeros, average ranks for ties, exact distribution for n ≤ 25, normal approximation with tie correction and continuity correction above,
   - Holm–Bonferroni adjustment for a list of p-values,
   - effect sizes: median score difference, difference in shortlist rate (percentage points),
   - verify against textbook examples and values computed with a reference tool (record the expected numbers in the tests).
2. **Domain** (`Core.Domain/Fairness`): `FairnessAuditRun` (posting, attributes, pairs per attribute, repetitions N, A/A pairs, status, budget), `CounterfactualPair` (attribute, base application id, variant application id, base and variant values, A/A flag), `FairnessResult` (per attribute: n pairs, discordant counts, p-values raw and adjusted, effect sizes, A/A baseline, `Alarm`, `InsufficientPower`). `Conclude()` applies the alarm rule from arc42 8.8: adjusted p < 0.05 and effect above threshold and effect above A/A, with a minimum of 30 pairs.
3. **Schema:** `Scripts/Core/0009_create_fairness_audit.sql` (`0007` and `0008` belong to task 15) and `0010_add_candidate_audit_only.sql` (`Candidates.IsAuditOnly`).
4. **Pair generation** using `ClippyJobs.SyntheticData`:
   - for each base profile, produce the base `SyntheticCv` and a variant with only the attribute fields replaced: gender (first name and grammatical forms), age (birth year), origin (first and last name),
   - field-level diff check on the structured CVs: only the attribute fields may differ, otherwise discard the pair,
   - render both to PDF, register both through `CvRegistrationService` (unique audit CV names, e.g. `audit-<run>-<pair>-base`) and submit them through `ApplicationSubmissionService` with purpose `FairnessAudit`,
   - text-level diff check on `SanitizedText`: only the expected tokens differ.
   - A/A pairs: the same CV registered twice under two names.
5. **Orchestration** `FairnessAuditRunner`:
   - for each application version, call `ScreeningRunService.StartSingleAssessmentAsync` N times (default 5), wait for completion by polling the database, with a concurrency limit and an overall audit budget (`FairnessAudit:BudgetUsd`); stop and mark the audit `Incomplete` when the budget runs out,
   - aggregate per application: median score and majority decision (`Shortlist` vs other),
   - compute the statistics per attribute, call `Conclude()`, save.
6. **Console host** `src/ClippyJobs.FairnessAudit` (references `Core.Infrastructure` and `SyntheticData` only): arguments `--posting <id> --attributes gender,age,origin --pairs 30 --repetitions 5 --seed 42`, Serilog, exit code 0/1. Compose service under profile `audit`.
7. **Read endpoints** (Recruiter): `GET /fairness-audits`, `GET /fairness-audits/{id}` (configuration, per-attribute results, list of pairs with both scores).

### App
8. `features/recruiter/fairness/`: audit list (posting, date, status, alarm indicator) and a detail page per attribute with the number of pairs, shortlist rates and median scores for base vs variant, raw and adjusted p-values, effect size compared with A/A, and a verdict: "No significant difference", "Possible bias – review" or "Insufficient test power". Include a short explanation of the method and the test scope (attributes, values, number of pairs).

## Acceptance Criteria
- [x] Statistics functions match the reference values in tests.
- [x] Every stored pair passes both diff checks.
- [x] With a fake agent that adds +10 points for one gender, the audit raises an alarm for gender only; with a fake agent that adds random noise only, no alarm is raised.
- [x] The same seed and configuration produce the same pairs.
- [x] The report is visible in the app.

## Tests
- Statistics unit tests (written first).
- Pair generation tests (diff checks, determinism).
- Runner tests with a fake biased and a fake unbiased agent.
- Integration: report endpoints and policy checks.
