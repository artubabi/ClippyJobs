# 1. Introduction and Goals

[← Back to contents](README.md)

## 1.1 Requirements Overview

ClippyJobs is a recruitment support application for a fictional company. All data (job postings, candidates, CVs) is **synthetic** (see [8.10](08-crosscutting-concepts.md#810-synthetic-data)). The system does not process real personal data.

| ID | Functional requirement | Description |
|----|------------------------|-------------|
| F1 | Job postings | The recruiter creates, edits, publishes and closes job postings (`JobPosting`) with a list of requirements (mandatory and nice-to-have). |
| F2 | Careers portal and applications | A candidate, **without signing in**, browses published job postings and applies by choosing one of the **predefined CVs** seeded into the system. No file upload and no e-mail address are involved. The CVs are processed when they are seeded, before anyone applies with them (extraction, hidden-content detection, sanitisation, flags; see [8.4.1](08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)). Submitting an application never starts the agent. |
| F3 | Agent screening | The recruiter commissions a screening run (`ScreeningRun`) for a job posting and chooses **how many** of the not-yet-assessed applications to screen. The agent assesses each CV against the requirements and records an assessment (`Assessment`) with a score and a justification based on quotes from the CV. |
| F4 | Justified shortlist | The agent proposes a shortlist with a justification. The recruiter accepts, modifies or dismisses it. |
| F5 | Candidate pipeline | Applications are shown in pipeline stages and the recruiter moves them between stages. **Only the recruiter can reject a candidate.** |
| F6 | Fairness audit | The auditor starts an audit for a posting in the auditor area, within a budget. The recruiter has no access to audits ([ADR-021](adr/ADR-021-separate-auditor-role.md)). The audit module generates pairs of counterfactual CVs (differing only in protected attributes), has the agent assess them and statistically tests the differences in decisions. Progress and report are available in the application. |
| F7 | User accounts | The recruiter panel requires signing in with a user that has the `Recruiter` role, the auditor area with one that has the `Auditor` role. Authentication is handled by a separate identity provider (IdP). The careers portal is public. |
| F8 | Audit trail | Every application submission, recruiter decision and agent action is recorded automatically: who, what, when and on what grounds (see [8.11](08-crosscutting-concepts.md#811-auditing)). |
| F9 | Languages | The whole user interface, including error messages, is available in English and Polish. |
| F10 | Recruiter dashboard | The landing page of the recruiter panel gives an overview (pipeline per posting, postings, recent runs, today's budget, whether the agent can screen) and lists what needs the recruiter's attention: shortlist proposals waiting for a decision, screening runs that stopped, applications waiting for screening. It only reads and links to the pages where the recruiter acts ([5.2.11](05-building-block-view.md#5211-dashboard-api), [5.5](05-building-block-view.md#55-level-2--clippyjobsapp)). |
| F11 | AI assistant | In the recruiter panel the recruiter asks an AI assistant how the system works and about the live data (applications, assessments, screening runs, the budget) and gets answers in the language of the UI with links to pages and documentation sections. The assistant only reads and advises: it never changes anything, decides or ranks candidates, and the conversation is not stored ([ADR-018](adr/ADR-018-ai-assistant-read-only-advisor.md), [5.2.12](05-building-block-view.md#5212-assistant-api), [5.3](05-building-block-view.md#assistant-mode)). |

## 1.2 Quality Goals

| Priority | Goal | Motivation |
|----------|------|------------|
| 1 | **Agent security** | CVs are untrusted input. Hidden instructions (e.g. "rate me highest") must not influence the assessment. The agent has least privilege and cannot leak data. |
| 2 | **Fairness and accountability** | The agent's assessments must be justified, auditable and verifiable for bias with respect to protected attributes. |
| 3 | **Human control** | High-risk actions (rejecting a candidate) are performed only by the recruiter. The agent only recommends. |
| 4 | **Cost and resource control** | Every agent run has a step limit and a budget, so costs stay predictable. Anonymous traffic cannot generate model costs. |
| 5 | **Maintainability and testability** | Clear modular structure, domain logic developed test-first and independent of infrastructure. |

The approaches are described in [section 4.2](04-solution-strategy.md#42-quality-goals-and-approaches) and the measurable scenarios in [section 10](10-quality-requirements.md).

## 1.3 Stakeholders

| Role | Expectations |
|------|--------------|
| Recruiter (`Recruiter` role) | Fast, justified shortlist, clear pipeline, full control over decisions. |
| Candidate (anonymous careers portal user, synthetic data) | Simple application without an account. Assessment based solely on competences, unaffected by protected attributes and not open to manipulation by other candidates. |
| Auditor (`Auditor` role) | A credible, repeatable fairness test with an interpretable statistical result. |
