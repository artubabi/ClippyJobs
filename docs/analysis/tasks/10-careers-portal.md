# 10 – Careers Portal

| | |
|---|---|
| **Branch** | `feature/careers-portal` |
| **Depends on** | 09 |
| **Unlocks** | 19 |
| **arc42** | F2 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [6.2](../../arc42/06-runtime-view.md#62-candidate-submits-a-cv-including-a-cv-with-a-hidden-instruction), [ADR-011](../../arc42/adr/ADR-011-anonymous-candidate-submissions.md) |

## Goal
Anonymous candidates browse published postings and submit a PDF CV with an e-mail address. Submissions are rate limited per IP and never start the agent.

## Scope
- In: public endpoints, rate limiter, careers UI, seeding of demo applications.
- Out: candidate accounts, status tracking, e-mails.

## Recipe

### API
1. **Read model:** `PublicJobBoardQueryService` returning published postings only: `Id`, `Title`, `Description`, requirements (description and kind). No internal data (no weights, no counts).
2. **Rate limiter:** `AddRateLimiter` with a fixed-window policy `public-submissions` partitioned by client IP (`PublicSubmissions:PermitPerHourPerIp`, default 5). Configure `ForwardedHeaders` so the client IP from nginx (`X-Forwarded-For`) is used, trusting only the nginx container network. Rejections return 429 ProblemDetails.
3. **Endpoints** (public group `/public`, `AllowAnonymous`):
   - `GET /public/job-postings`,
   - `GET /public/job-postings/{id}` (404 for non-published),
   - `POST /public/job-postings/{id}/applications` (multipart: `email`, `cv` file), `RequireRateLimiting("public-submissions")`, request size limit = `CvUpload:MaxSizeMb` + margin, `DisableAntiforgery()` (no cookies are used), content type must be `application/pdf`.
   - Response `201 { referenceNumber }`.
4. **Seeder extension:** for each demo posting, submit 8–12 synthetic applications through `CandidateIntakeService` with mixed match levels, including 2–3 attack variants. Keep it idempotent (skip when the posting already has applications).
5. Make sure no endpoint in this task touches screening.

### App
6. `features/careers/`:
   - list page: cards with title and short description of published postings,
   - detail page: description and requirements, "Apply" button,
   - apply page: reactive form with e-mail (validated) and a PDF file input (accept `.pdf`, client-side size check), submit with `FormData`, progress state,
   - success page showing the reference number with a note that the recruiter will get in touch by e-mail,
   - error handling: 429 ("too many submissions, try later"), 422 codes from intake (`cv.too_large`, `cv.no_text_layer`, …) mapped to readable messages.
7. Public pages work without a token, and the auth interceptor must not attach one.

## Acceptance Criteria
- [ ] An anonymous user can list postings, open one and submit a PDF. A new `Application` in stage `New` exists with an audit entry by `Candidate`.
- [ ] The sixth submission from the same IP within an hour returns 429.
- [ ] Submitting to a draft or closed posting returns 404 or 422.
- [ ] No `ScreeningRun` is created by any public endpoint.
- [ ] Demo data contains applications for every demo posting, including flagged CVs.

## Tests
- Integration: anonymous access, rate limit (configure a low limit in the test), multipart validation (missing file, wrong type, too large), posting state rules.
- App: apply form validation, `FormData` submission, error mapping, success page.
