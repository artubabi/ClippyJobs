# ADR-011: Anonymous Applications with Predefined, Seeded CVs

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Candidates have no accounts, so applying must be possible without signing in. A public endpoint that accepts files or personal data is an attack surface (spam, malicious PDFs) and could receive real personal data by mistake, which the system must never process.

## Decision
- `ClippyJobsApp` contains public routes (published postings and the application form) and the recruiter panel behind sign-in, in one Angular application.
- Candidates **cannot upload CVs or provide contact data**. They choose one of the predefined CVs seeded into the system ([8.10](../08-crosscutting-concepts.md#810-synthetic-data)). The API receives only the CV name: `POST /api/public/job-postings/{id}/applications { cvName }`. The candidate receives an application number.
- Public endpoints (`/api/public/*`) are explicitly marked `AllowAnonymous`. They return only published posting data and CV names, and accept applications only for `Published` postings, one active application per CV and posting ([ADR-015](ADR-015-one-active-application-per-cv-and-posting.md)).
- Abuse protection: per-IP token bucket ([8.4.4](../08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)) and **no automatic screening**. Only the recruiter starts the agent, so anonymous traffic generates no model cost.

## Consequences
- (+) No real personal data or malicious files can enter the system through the portal.
- (+) Agent costs stay under the recruiter's control.
- (−) The careers portal is a demonstration, not a realistic application process.
- (−) A per-IP rate limit can be bypassed from many addresses (no CAPTCHA). This is a deliberate simplification.
