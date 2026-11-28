# 20 – Re-application After Rejection

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/reapply-after-rejection` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [5.2.5](../../arc42/05-building-block-view.md#525-public-api), [8.1](../../arc42/08-crosscutting-concepts.md#candidate-pipeline), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [11](../../arc42/11-risks-and-technical-debt.md) |

## Goal
A CV can be used again for the same posting once the earlier application is `Rejected`, and the careers portal shows **before** sending which CVs are already used for the posting.

## Scope
- In: the new uniqueness rule, the public API change, the apply page, a new ADR, arc42 and demo updates.
- Out: a withdrawn stage (the pipeline has none), a candidate account, authentication for applicants.

## Background
Today one application per CV and posting is allowed: the table has `UQ_Applications_Candidate_Posting UNIQUE (CandidateId, JobPostingId)` ([`0004_create_applications.sql`](../../../ClippyJobsApi/src/ClippyJobs.DbMigrator/Scripts/Core/0004_create_applications.sql)) and `ApplicationSubmissionService` answers `409 application.already_submitted`. The rule is a spam control (T6, R12). The apply page only learns about it when the visitor presses send.

## Recipe

### API
1. **Decision record.** New ADR: one *active* application per CV and posting (active = any stage except `Rejected`). Record the accepted demo trade-off: the public flag below reveals which fictional CV names applied to a posting. A real system would tie it to the signed-in candidate. Add the ADR to the decision list in arc42 9.
2. **Migration** `0011_…sql`: replace the unique constraint with a filtered unique index on `(CandidateId, JobPostingId) WHERE Stage <> N'Rejected'`. The migration must keep the name check in the service working (`Candidate_Posting` appears in the constraint name today, see `ApplicationSubmissionService`).
3. **Domain and service.** `IApplicationRepository.ExistsAsync` becomes `ExistsActiveAsync` (stage not `Rejected`). A new application is allowed when every earlier one is `Rejected`. The unique-violation translation keeps the same code for a race.
4. **Public endpoint.** `GET /public/cvs` gets an optional `jobPostingId` query. With it every item also carries `alreadyApplied` (an active application exists for this CV and posting). Unknown or unpublished postings give `404 job_posting.not_found` like the other public endpoints. Rate limit and anonymous policy stay.
5. **Other code that assumes one application per pair.** Check and adapt: `ApplicationSeedStep` (the seeder must stay idempotent), the fairness audit pairs (they use `FairnessAudit` applications and their own CVs), the pipeline list (a rejected earlier application and a new one are two rows).

### App
6. **Apply page.** Load the CV list with the posting id. A CV with `alreadyApplied` is disabled in the list and labelled "Already applied" (EN and PL). The submit-time `409` stays as the safety net with its existing message.
7. **Messages.** Check the text of `application.already_submitted` in `en.json` and `pl.json`: it must say "Choose another CV, or wait until the earlier application is decided".

### Docs
8. arc42 5.2.5 (endpoint and the new rule), 8.1 if a sentence mentions it, 8.4.4 or 8 table row "Mass anonymous applications" and R12 in 11, glossary if needed, the demo text on duplicate applications ([`docs/demo.md`](../../demo.md)).

## Acceptance Criteria
- [ ] A second application with the same CV and posting is refused while the first is active (`409 application.already_submitted`).
- [ ] After the first one is `Rejected`, the same CV can apply again and the pipeline shows both applications.
- [ ] Two simultaneous requests still give one `201` and the rest `409`.
- [ ] The CV list of the apply page disables used CVs before sending.
- [ ] The new ADR exists and arc42 matches the code.

## Tests
- Domain/service: new application allowed after rejection, refused while `New`, `Assessed`, `Shortlisted`, `Interviewed` or `Offer`.
- Integration: the migration and the filtered index (including the concurrent-duplicate test of `PublicEndpointsTests`), `GET /public/cvs?jobPostingId=` with and without a used CV, unknown posting.
- Seeder: running it twice does not duplicate applications.
- Angular: disabled option and label, translated text, the `409` fallback.
