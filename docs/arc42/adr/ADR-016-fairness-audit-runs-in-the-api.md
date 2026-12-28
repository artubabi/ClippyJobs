# ADR-016: The Fairness Audit Runs in the API Process

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. Superseded for the user by [ADR-021](ADR-021-separate-auditor-role.md): the auditor, not the recruiter, starts, follows and cancels an audit, in the auditor area.

## Context
The fairness audit ([ADR-008](ADR-008-fairness-audit-counterfactual-templates-stat-tests.md)) was a console host started with `docker compose --profile audit run`. A recruiter needs a shell for it, and it is the only feature of the recruiter panel that cannot be used from the browser. A standard audit makes about 1000 single-assessment runs and costs about 50 USD ([8.4.4](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), so starting it from a button needs safety rails. `ClippyJobs.SyntheticData` references `Core.Application`, so `Core.Application` cannot reference the counterfactual generator and the CV renderer directly.

## Decision
- The orchestration (`FairnessAuditRunner`, `AssessmentCollector`, `FairnessAuditRequest`) lives in `Core.Application` and builds the pairs through the port `IAuditPairSource`, which `ClippyJobs.SyntheticData` implements. The API references `SyntheticData` ([5.6](../05-building-block-view.md#56-level-2--fairness-audit-execution)).
- `FairnessAuditService` validates and creates the audit in `Running`. A hosted background service in the API (the pattern of `ScreeningRunTimeoutService`) runs it from an in-memory queue, **one audit at a time**, in a new DI scope with the actor `System`. Cancelling and application shutdown end the audit `Incomplete` with what was collected.
- An audit is never resumed. When the API starts, audits left `Running` by a previous process end `Incomplete` (with the assessments that exist) or `Failed` (`interrupted`).
- Audit runs are **not** counted by the daily screening budget. Each audit has its own budget, entered in the start dialog (default and upper limit are settings, [7.2](../07-deployment-view.md#72-configuration-and-secrets)).
- The console host, its Dockerfile and the compose profile are removed.

Rejected alternatives:
- **A worker container** with a queue table: more infrastructure and a second deployment unit for one feature that runs rarely and never in parallel.
- **Keeping a thin CLI** next to the button: two entry points to test and document for the same use case.
- **A shared daily budget** for screening and audits: a standard audit would need a daily limit of 60 USD or more, which removes the protection of the daily budget for screening, and a large audit would block screening for the rest of the day.

## Consequences
- (+) A recruiter starts, follows and cancels an audit in the browser, with the cost estimated and confirmed before the start.
- (+) Screening is never blocked by an audit, and an audit can never spend more than its own budget.
- (−) An audit uses the API process: a restart interrupts it (it ends `Incomplete` or `Failed`, it is not resumed), and with several API instances "one at a time" would need a database lock instead of the in-process slot.
- (−) The API image contains the synthetic data library (CV templates, fonts, PDF renderer).
