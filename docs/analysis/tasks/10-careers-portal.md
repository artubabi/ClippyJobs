# 10 – Careers Portal

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/careers-portal` |
| **Depends on** | 09 |
| **Unlocks** | 11, 17 |
| **arc42** | F2 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.2](../../arc42/06-runtime-view.md#62-cv-seeding-and-candidate-application-including-a-cv-with-a-hidden-instruction), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [ADR-011](../../arc42/adr/ADR-011-anonymous-applications-with-predefined-cvs.md) |

## Goal
Anonymous candidates browse published postings and apply by choosing one of the predefined, seeded CVs. The API receives only the CV name. Submissions are rate limited per IP with a token bucket and never start the agent.

## Scope
- In: `Application` (creation, stage `New`), `ApplicationSubmissionService`, public read model, public endpoints, token bucket rate limiter, careers UI, seeding of demo applications.
- Out: CV upload or contact data (not part of the system), status tracking, pipeline transitions (task 11).

## Recipe

### API
1. **Domain (test-first)** `Application` (aggregate root, class name `JobApplication` because `Application` clashes with the `Core.Application` namespace): `Id`, `CandidateId`, `JobPostingId`, `Purpose` (`Recruitment`/`FairnessAudit`), `Stage` = `New`, `SubmittedAt`, `ReferenceNumber` (random, non-sequential, e.g. 10 base32 characters). `Application.Submit(posting, candidate, purpose, clock)` requires the posting to be `Published` (except for `FairnessAudit`). `IApplicationRepository` with `ExistsAsync(candidateId, postingId)`.
2. **Schema:** `Scripts/Core/0004_create_applications.sql`: `Applications` (unique `ReferenceNumber`, unique `(CandidateId, JobPostingId)`, index on `(JobPostingId, Stage, SubmittedAt)`).
3. **Application service** `ApplicationSubmissionService.ApplyAsync(postingId, cvName, purpose)`: load the posting and the candidate by `CvName` (unknown → `NotFoundException("cv.not_found")`), reject duplicates (`ConflictException("application.already_submitted")`), create and save the `Application`, return `ReferenceNumber`. The audit entry (actor `Candidate`, or `System` for seed and audit) comes from the interceptor.
4. **Read model:** `PublicJobBoardQueryService` returning published postings only (`Id`, `Title`, `Description`, requirements with description and kind; no weights or counts) and the list of CV names.
5. **Rate limiter:** `AddRateLimiter` with a token bucket policy `PublicSubmissions` partitioned by client IP (`AddTokenBucketLimiter`, parameters from `RateLimiting:PublicSubmissions`, defaults in arc42 8.4.4, `QueueLimit = 0`). Configure `ForwardedHeaders` so the client IP from nginx (`X-Forwarded-For`) is used, trusting only the nginx container network. Rejections return 429 with code `rate_limit.exceeded`.
6. **Endpoints** (public group `/public`, `AllowAnonymous`; the list and the errors are in [arc42 5.2.5](../../arc42/05-building-block-view.md#525-public-api)):
   - `GET /public/job-postings`,
   - `GET /public/job-postings/{id}` (404 for non-published),
   - `GET /public/cvs` → `[{ cvName }]`,
   - `POST /public/job-postings/{id}/applications` with JSON body `{ cvName }`, `RequireRateLimiting("PublicSubmissions")`. No multipart and no file upload.
   - Response `201 { referenceNumber }`.
7. **Seeder extension:** for each demo posting, submit 8–12 demo applications through `ApplicationSubmissionService` with mixed match levels, including 2–3 attack CVs. Keep it idempotent (skip when the posting already has applications). Leave some CVs unused so that candidates can still apply with them in the demo.
8. Make sure no endpoint in this task touches screening.

### App
9. `features/careers/`:
   - list page: cards with title and short description of published postings,
   - detail page: description and requirements, "Apply" button,
   - apply page: a select listing the CV names from `GET /api/public/cvs`, and a submit button,
   - success page showing the reference number,
   - error handling: the careers pages show errors inline (the global toast is switched off for these calls), with texts for `rate_limit.exceeded`, `cv.not_found`, `application.already_submitted`, … translated in `en.json` and `pl.json`.
10. Public pages work without a token, and the auth interceptor must not attach one.

## Acceptance Criteria
- [x] An anonymous user can list postings, open one, choose a CV and apply. A new `Application` in stage `New` exists with an audit entry by `Candidate`.
- [x] Applying with an unknown CV name returns 404, and applying twice with the same CV to the same posting returns 409.
- [x] Once the per-IP bucket is empty, the next submission returns 429.
- [x] Submitting to a draft or closed posting returns 404 or 422.
- [x] No `ScreeningRun` is created by any public endpoint.
- [x] Demo data contains applications for every demo posting, including flagged CVs.

## Tests
- Domain unit tests (test-first): `Application.Submit` rules, reference number format and uniqueness.
- Integration: anonymous access, rate limit (configure a small bucket in the test), unknown CV, duplicate application, posting state rules, audit entry.
- App: apply form, error mapping, success page.
