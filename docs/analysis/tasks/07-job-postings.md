# 07 – Job Postings

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/job-postings` |
| **Depends on** | 06 |
| **Unlocks** | 08 |
| **arc42** | F1 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [5.2.1](../../arc42/05-building-block-view.md#521-domain-modules), [8.1](../../arc42/08-crosscutting-concepts.md#81-domain-model) |

## Goal
The recruiter manages job postings and their requirements: create, edit, publish and close. This is the first full vertical slice (domain → persistence → API → UI) and sets the pattern for later tasks.

## Scope
- In: `JobPosting` and `JobRequirement`, schema script, repository, `JobPostingService`, recruiter endpoints, recruiter UI.
- Out: public listing (task 10).

## Recipe

### API
1. **Domain (test-first)** in `Core.Domain/Jobs`:
   - `JobPosting` (aggregate root): `Id`, `Title`, `Description`, `Status` (`Draft`/`Published`/`Closed`), `CreatedAt`, `PublishedAt`, private `List<JobRequirement>`.
   - Behaviour: `Create(title, description, clock)`, `Edit(title, description)` (not when `Closed`), `AddRequirement(description, kind, weight)`, `RemoveRequirement(id)`, `Publish(clock)` (requires at least one `Mandatory` requirement, only from `Draft`), `Close(clock)` (only from `Published`).
   - `JobRequirement`: `Id`, `Description` (non-empty, max length), `Kind` (`Mandatory`/`NiceToHave`), `Weight` (1–5), `Position` (insertion order, so the list keeps its order).
   - Requirements of a `Closed` posting cannot change. The last mandatory requirement of a `Published` posting cannot be removed.
   - Invariant violations throw `FriendlyException` (or `ConflictException`) with stable codes (e.g. `job_posting.no_mandatory_requirement`, `job_posting.closed`).
2. **Schema:** `Scripts/Core/0002_create_job_postings.sql` (`JobPostings`, `JobRequirements` with FK and cascade).
3. **Infrastructure:** `JobPostingConfiguration` (backing field for requirements, enums as strings), `IJobPostingRepository` (Domain) and `JobPostingRepository` (Infrastructure, `GetByIdAsync` includes requirements, `ListAsync(status filter)`).
4. **Application:** `JobPostingService` with one method per use case (`CreateAsync`, `UpdateAsync`, `AddRequirementAsync`, `RemoveRequirementAsync`, `PublishAsync`, `CloseAsync`, `GetAsync`, `ListAsync`). Each loads the aggregate, calls entity behaviour and saves. Audit entries are written by the interceptor. DTOs: `JobPostingDto`, `JobRequirementDto`.
5. **Endpoints** (Recruiter group, mapped as `/job-postings`):
   - `GET /job-postings?status=`, `GET /job-postings/{id}`,
   - `POST /job-postings`, `PUT /job-postings/{id}`,
   - `POST /job-postings/{id}/requirements`, `DELETE /job-postings/{id}/requirements/{requirementId}`,
   - `POST /job-postings/{id}/publish`, `POST /job-postings/{id}/close`.
   Request validation (lengths, required fields) returns 400 `validation_failed` with field errors. The endpoint list, result shapes and error codes are in [arc42 5.2.4](../../arc42/05-building-block-view.md#524-recruiter-api). `JobRequirement` is marked `IAggregateMember`, so the audit interceptor records requirement changes under the posting ([arc42 8.11](../../arc42/08-crosscutting-concepts.md#811-auditing)).

### App
6. `features/recruiter/job-postings/`:
   - `JobPostingsApiService` (typed HTTP client),
   - list page (table with status filter, "New posting"),
   - editor page (title, description, requirements editor with kind and weight; Save, Publish and Close buttons enabled according to status).
7. Add translation keys for all texts and the new error codes (`errors.job_posting.*`) in `en.json` and `pl.json`.
8. Add "Job postings" to the recruiter navigation.

## Acceptance Criteria
- [x] A posting without a mandatory requirement cannot be published (422 with code).
- [x] A closed posting cannot be edited (409).
- [x] Every state change creates an `AuditLogEntry` with actor `Recruiter`.
- [x] The recruiter can do the full flow in the UI, in both languages: create → add requirements → publish → close.
- [x] Endpoints are unreachable for anonymous users and agent tokens.

## Tests
- Domain unit tests (written first) for all invariants and transitions.
- Application tests with a fake repository.
- Integration tests: CRUD and transitions against SQL Server, audit entries, policy checks, schema consistency still green.
- App: API service and editor component (button states by status, translated error display).
