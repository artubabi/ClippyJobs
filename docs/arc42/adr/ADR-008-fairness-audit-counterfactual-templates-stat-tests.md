# ADR-008: Fairness Audit – Template-based Counterfactuals and Statistical Tests

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. The host in the first point is superseded by [ADR-016](ADR-016-fairness-audit-runs-in-the-api.md): the audit runs in the API.

## Context
The system must credibly check whether the agent's decisions depend on protected attributes. The test must be repeatable, robust to model non-determinism and able to distinguish an effect from noise. Generating variants with an LLM was considered, but such variants can change more than the attribute under test.

## Decision
- ~~`ClippyJobs.FairnessAudit` is a separate console application that uses Core and `ClippyJobs.SyntheticData`.~~ Superseded by [ADR-016](ADR-016-fairness-audit-runs-in-the-api.md).
- Counterfactual pairs are generated deterministically from structured CV templates by replacing only the fields of a protected attribute with values from a dictionary. Both versions are rendered to PDF and go through CV registration (extraction and sanitisation). A diff check runs on the template and on the text extracted from the PDF.
- Each CV version is assessed N times. An A/A control measures the noise.
- Tests: exact McNemar for the shortlist decision, Wilcoxon signed-rank for the score, Holm correction. An alarm requires statistical significance, a practical effect threshold and an effect larger than the A/A noise.
- With too few pairs the report states insufficient test power.

## Consequences
- (+) Repeatability (fixed seed), isolation of the variable under test, interpretable result.
- (−) Template CVs are less natural than real ones, so the result describes the agent's behaviour on synthetic data.
- (−) Cost: number of assessments = pairs × 2 × N (+ A/A), bounded by the audit budget.
