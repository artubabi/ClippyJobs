# ADR-021: Separate Auditor Role for the Fairness Audit

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
The recruiter uses the agent's assessments to choose candidates. Until now the same person also started the fairness audit of that agent, spent its budget and read its report. The person who depends on a tool should not control the check of that tool, and a recruiter does not need the statistics of the report to assess a CV.

## Decision
- A user role `Auditor` owns the fairness audit: it starts, follows, cancels and reads audits in its own area of the web app.
- The recruiter does not start, cancel or see audits: not in the navigation, on a posting, on the dashboard or through the assistant, and the API answers `403`.
- The auditor does not work with candidates: no postings management, pipeline, CVs, screening, shortlists, dashboard or assistant, and the API answers `403`. To choose what to audit, the auditor gets only the id, title and status of the postings.
- Both roles sign in on one page, and the role decides which area opens.
- The MCP server and the assistant have no audit data. The assistant may still explain from the documentation what an audit is.

Rejected:
- *A read-only report for the recruiter:* it distracts from assessing CVs.
- *An `Admin` role with everything:* it removes the separation.

## Consequences
- (+) The check of the agent is separate from its use, and the audit trail shows who started and cancelled an audit.
- (+) The recruiter panel is smaller.
- (−) The recruiter does not learn from the system that an audit raised an alarm. The auditor must pass it on outside the system.
- (−) There is a second demo account.
