# 07 – Job Postings

| | |
|---|---|
| **Branch** | `feature/job-postings` |
| **Depends on** | 04, 06 |
| **Unlocks** | 08 |
| **arc42** | F1 in [1.1](../../arc42/01-introduction-and-goals.md#11-requirements-overview), [5.2.1](../../arc42/05-building-block-view.md#521-domain-modules), [8.1](../../arc42/08-crosscutting-concepts.md#81-domain-model) |

## Goal
The recruiter manages job postings and their requirements: create, edit, publish and close. This is the first full vertical slice (domain → persistence → API → UI) and sets the pattern for later tasks.

## Scope
- In: `JobPosting` and `JobRequirement`, the audit log writer, schema script, repository, `JobPostingService`, recruiter endpoints, recruiter UI.
- Out: public listing (task 10).

## Recipe

### API
1. **Domain (test-first)** in `Core.Domain/Jobs`:
   - `JobPosting` (aggregate root): `Id`, `Title`, `Description`, `Status` (`Draft`/`Published`/`Closed`), `CreatedAt`, `PublishedAt`, private `List<JobRequirement>`.
   - Behaviour: `Create(title, description, clock)`, `Edit(title, description)` (not when `Closed`), `AddRequirement(description, kind, weight)`, `RemoveRequirement(id)`, `Publish(clock)` (requires at least one `Mandatory` requirement, only from `Draft`), `Close(clock)` (only from `Published`).
   - `JobRequirement`: `Id`, `Description` (non-empty, max length), `Kind` (`Mandatory`/`NiceToHave`), `Weight` (1–5).
   - Requirements of a `Closed` posting cannot change.
   - Invariant violations throw `DomainValidationException` or `DomainConflictException` with stable codes (e.g. `job_posting.no_mandatory_requirement`).
2. **Auditing** in `Core.Domain/Auditing`: `AuditLogEntry` and `IAuditLog` port (`Record(actor, action, entityType, entityId, reason)`). Implementation in Infrastructure adds the entry to the `DbContext`, so it is committed by the same `SaveChangesAsync`.
3. **Schema:** `Scripts/0002_create_job_postings.sql` (`JobPostings`, `JobRequirements` with FK and cascade).
4. **Infrastructure:** `JobPostingConfiguration` (backing field for requirements, enums as strings), `IJobPostingRepository` (Domain) and `JobPostingRepository` (Infrastructure, `GetByIdAsync` includes requirements, `ListAsync(status filter)`).
5. **Application:** `JobPostingService` with one method per use case (`CreateAsync`, `UpdateAsync`, `AddRequirementAsync`, `RemoveRequirementAsync`, `PublishAsync`, `CloseAsync`, `GetAsync`, `ListAsync`). Each loads the aggregate, calls entity behaviour, writes an audit entry (actor `Recruiter`) and saves. DTOs: `JobPostingDto`, `JobRequirementDto`.
6. **Endpoints** (Recruiter group, mapped as `/job-postings`):
   - `GET /job-postings?status=`, `GET /job-postings/{id}`,
   - `POST /job-postings`, `PUT /job-postings/{id}`,
   - `POST /job-postings/{id}/requirements`, `DELETE /job-postings/{id}/requirements/{requirementId}`,
   - `POST /job-postings/{id}/publish`, `POST /job-postings/{id}/close`.
   Request validation (lengths, required fields) returns 400 ProblemDetails.

### App
7. `features/recruiter/job-postings/`:
   - `JobPostingsApiService` (typed HTTP client),
   - list page (table with status filter, "New posting"),
   - editor page (title, description, requirements editor with kind and weight, Save, Publish, Close buttons enabled according to status),
   - domain errors shown from ProblemDetails `code` with readable messages.
8. Add "Job postings" to the recruiter navigation.

## Acceptance Criteria
- [ ] A posting without a mandatory requirement cannot be published (422 with code).
- [ ] A closed posting cannot be edited (409).
- [ ] Every state change creates an `AuditLogEntry`.
- [ ] The recruiter can do the full flow in the UI: create → add requirements → publish → close.
- [ ] Endpoints are unreachable for anonymous users and agent tokens.

## Tests
- Domain unit tests (written first) for all invariants and transitions.
- Application tests with a fake repository and audit log.
- Integration tests: CRUD and transitions against SQL Server, policy checks, schema consistency still green.
- App: API service and editor component (button states by status, error display).
