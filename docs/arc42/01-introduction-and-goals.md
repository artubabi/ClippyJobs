# 1. Introduction and Goals

## 1.1 Requirements Overview

ClippyJobs is a recruitment support application for a fictional company. All data (job postings, candidates, CVs) is **synthetic**. The system does not process real personal data.

| ID | Functional requirement | Description |
|----|------------------------|-------------|
| F1 | Job postings | The recruiter creates, edits, publishes and closes job postings (`JobPosting`) with a list of requirements (mandatory and nice-to-have). |
| F2 | Careers portal and applications | A candidate, **without signing in**, browses published job postings and submits an application: a CV as a **PDF** and an e-mail address. The system extracts the visible text, detects hidden content, sanitises the CV and flags suspicious content. Submitting an application never starts the agent. |
| F3 | Agent screening | The recruiter commissions a screening run (`ScreeningRun`) for a job posting and chooses **how many** of the not-yet-assessed CVs assigned to that posting should be screened. The agent assesses each CV against the requirements and records an assessment (`Assessment`) with a score and a justification based on quotes from the CV. |
| F4 | Justified shortlist | The agent proposes a shortlist with a justification. The recruiter accepts, modifies or dismisses it. |
| F5 | Candidate pipeline | Applications are shown in pipeline stages and the recruiter moves them between stages. **Only the recruiter can reject a candidate.** |
| F6 | Interview scheduling | The recruiter defines time slots and schedules interviews with shortlisted candidates. The system prevents scheduling conflicts and creates in-app reminders. |
| F7 | Fairness audit | The audit module generates pairs of counterfactual CVs (differing only in protected attributes), has the agent assess them and statistically tests the differences in decisions. The report is available in the application. |
| F8 | Recruiter account | The recruiter panel requires signing in to the single account with the `Recruiter` role. Authentication is handled by a separate, simplified identity provider (IdP). The careers portal is public. |
| F9 | Audit trail | Every application submission, recruiter decision and agent action is recorded: who, what, when and on what grounds. |

## 1.2 Quality Goals

| Priority | Goal | Motivation |
|----------|------|------------|
| 1 | **Agent security** | CVs are untrusted input. Hidden instructions (e.g. "rate me highest") must not influence the assessment. The agent has least privilege and cannot leak data. |
| 2 | **Fairness and accountability** | The agent's assessments must be justified, auditable and verifiable for bias with respect to protected attributes. |
| 3 | **Human control** | High-risk actions (rejecting a candidate) are performed only by the recruiter. The agent only recommends. |
| 4 | **Cost and resource control** | Every agent run has a step limit and a budget, so costs stay predictable. Anonymous traffic cannot generate model costs. |
| 5 | **Maintainability and testability** | Clear modular structure, domain logic developed test-first and independent of infrastructure. |

Quality scenarios are listed in [section 10](10-quality-requirements.md).

## 1.3 Stakeholders

| Role | Expectations |
|------|--------------|
| Recruiter (the only user with an account) | Fast, justified shortlist, clear pipeline, convenient interview scheduling, full control over decisions. |
| Candidate (anonymous careers portal user, synthetic data) | Simple CV submission without creating an account. Assessment based solely on competences, unaffected by protected attributes and not open to manipulation by other candidates. |
| Development team | Clear architecture, conventions, tests and documentation consistent with the code. |
| Project assessors | A working application, demonstrated agent safeguards, complete arc42 documentation, ADRs and a threat model. |
| Fairness auditor (recruiter role) | A credible, repeatable fairness test with an interpretable statistical result. |
