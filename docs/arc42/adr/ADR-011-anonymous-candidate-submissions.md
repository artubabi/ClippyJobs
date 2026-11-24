# ADR-011: Anonymous Candidate Applications Through a Public Careers Portal

**Status:** Accepted

## Context
Candidates submit their own CVs and have no accounts, so applying must be possible without signing in. Only the recruiter has an account and a role. A public, unauthenticated endpoint accepting files is an attack surface: spam, malicious PDFs and attempts to generate agent costs.

## Decision
- `ClippyJobsApp` contains public routes (published postings and the application form) and the recruiter panel behind sign-in, in one Angular application.
- The form collects only **a PDF file and an e-mail address**. The candidate receives an application number. There is no status tracking and no e-mail sending.
- Public endpoints (`/api/public/*`) are explicitly marked `AllowAnonymous`. They return only published posting data and accept applications only for postings in the `Published` state. There is no public endpoint for reading applications.
- Abuse protection: **per-IP rate limit** on application submission, PDF limits (ADR-010) and **no automatic screening**. Only the recruiter starts the agent, so anonymous traffic generates no model cost.
- The IdP account (login and password as GUIDs) belongs to the recruiter (`Recruiter` role). All other endpoints require authentication.

## Consequences
- (+) Realistic process: candidates apply, the recruiter assesses.
- (+) Agent costs stay under the recruiter's control.
- (−) No verification of the candidate's identity or e-mail. Fake applications are possible, mitigated by the rate limit and recruiter review.
- (−) A per-IP rate limit can be bypassed from many addresses (no CAPTCHA). This is a deliberate simplification.
