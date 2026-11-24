# ClippyJobs – Implementation Analysis

This folder turns the architecture in [`docs/arc42`](../arc42/README.md) into an ordered list of implementation tasks. Each task is a self-contained recipe that an agent (or a developer) can execute on its own feature branch and deliver as one pull request into `test`.

## Current State (baseline)

| Area | State |
|------|-------|
| API | `ClippyJobsApi/ClippyJobsApi/` – single minimal API project with one `GET /` endpoint, solution `ClippyJobsApi/ClippyJobsApi.slnx`, Dockerfile, SDK pinned in `global.json` (10.0.404) |
| App | `ClippyJobsApp/` – empty Angular 22 app (standalone, routing, SCSS, Vitest via `ng test`, Prettier), nginx config proxying `/api/` → `api:8080` with the prefix stripped |
| Infrastructure | `docker-compose.yml` with `api` (host port 5000) and `app` (host port 8080) |
| Missing | Core projects, database, IdP, agent service, CI, tests, logging, all use cases |

## Task Order

| # | Task | Branch | Depends on | Area |
|---|------|--------|------------|------|
| 01 | [Solution structure](tasks/01-solution-structure.md) | `feature/solution-structure` | – | API |
| 02 | [CI pipeline](tasks/02-ci-pipeline.md) | `feature/ci-pipeline` | 01 | API, App |
| 03 | [Logging and error handling](tasks/03-logging-error-handling.md) | `feature/logging-error-handling` | 01 | API |
| 04 | [Database: DbUp and EF Core](tasks/04-database-dbup-efcore.md) | `feature/database-dbup-efcore` | 03 | API, infra |
| 05 | [App shell and routing](tasks/05-app-shell-routing.md) | `feature/app-shell-routing` | 02 | App |
| 06 | [Identity provider and authorisation](tasks/06-identity-provider-auth.md) | `feature/identity-provider-auth` | 03, 05 | IdP, API, App |
| 07 | [Job postings](tasks/07-job-postings.md) | `feature/job-postings` | 04, 06 | API, App |
| 08 | [Synthetic data library](tasks/08-synthetic-data-library.md) | `feature/synthetic-data-library` | 07 | API |
| 09 | [CV intake pipeline](tasks/09-cv-intake-pipeline.md) | `feature/cv-intake-pipeline` | 08 | API |
| 10 | [Careers portal](tasks/10-careers-portal.md) | `feature/careers-portal` | 09 | API, App |
| 11 | [Candidate pipeline](tasks/11-candidate-pipeline.md) | `feature/candidate-pipeline` | 09 | API, App |
| 12 | [Agent tool endpoints](tasks/12-agent-tool-endpoints.md) | `feature/agent-tool-endpoints` | 11 | API |
| 13 | [Agent service](tasks/13-agent-service.md) | `feature/agent-service` | 12 | Agent |
| 14 | [Screening runs](tasks/14-screening-runs.md) | `feature/screening-runs` | 13 | API, App |
| 15 | [Shortlist review](tasks/15-shortlist-review.md) | `feature/shortlist-review` | 14 | API, App |
| 16 | [Interview scheduling](tasks/16-interview-scheduling.md) | `feature/interview-scheduling` | 11 | API, App |
| 17 | [Scheduling worker](tasks/17-scheduling-worker.md) | `feature/scheduling-worker` | 14, 16 | API |
| 18 | [Fairness audit](tasks/18-fairness-audit.md) | `feature/fairness-audit` | 14 | API, App |
| 19 | [Agent security verification](tasks/19-agent-security-verification.md) | `feature/agent-security-verification` | 10, 15 | API, Agent |
| 20 | [README and demo](tasks/20-readme-and-demo.md) | `feature/readme-and-demo` | all | Docs |

## Dependency Graph

```mermaid
flowchart LR
    t01["01 solution-structure"] --> t02["02 ci-pipeline"]
    t01 --> t03["03 logging-error-handling"]
    t03 --> t04["04 database-dbup-efcore"]
    t02 --> t05["05 app-shell-routing"]
    t03 --> t06["06 identity-provider-auth"]
    t05 --> t06
    t04 --> t07["07 job-postings"]
    t06 --> t07
    t07 --> t08["08 synthetic-data-library"]
    t08 --> t09["09 cv-intake-pipeline"]
    t09 --> t10["10 careers-portal"]
    t09 --> t11["11 candidate-pipeline"]
    t11 --> t12["12 agent-tool-endpoints"]
    t12 --> t13["13 agent-service"]
    t13 --> t14["14 screening-runs"]
    t14 --> t15["15 shortlist-review"]
    t11 --> t16["16 interview-scheduling"]
    t14 --> t17["17 scheduling-worker"]
    t16 --> t17
    t14 --> t18["18 fairness-audit"]
    t10 --> t19["19 agent-security-verification"]
    t15 --> t19
    t17 --> t20["20 readme-and-demo"]
    t18 --> t20
    t19 --> t20
```

### Parallel Work

Tasks that share no dependency path can run in parallel on separate branches:

| After | Can run in parallel |
|-------|---------------------|
| 01 | 02, 03 |
| 03 + 02 | 04, 05 |
| 09 | 10, 11 |
| 11 | 12 → 13 → 14 → 15 (agent lane) and 16 (interview lane) |
| 14 | 15, 17 (after 16), 18 |

Task 13 can start in parallel with 12 once the HTTP contract of the agent endpoints (section "API contract" in task 12) is merged or agreed. Task 13 then tests against a fake API.

## Conventions for Every Task

### Workflow

1. Branch from the latest `test`: `git checkout test && git pull && git checkout -b <branch from the task>`.
2. Read the arc42 sections listed in the task before writing code.
3. Domain logic is written **test-first**: write the failing test, implement, refactor.
4. Commits are small and meaningful, authored as `artubabi <58470320+artubabi@users.noreply.github.com>`.
5. Push and open a pull request into `test`. Never merge it; the user merges.
6. If the implementation changes the architecture, update the affected `docs/arc42` section in the same PR. A new key decision needs a new ADR.

### Code Rules

Follow `CLAUDE.md`: primary constructors, minimal APIs with an explicit authorisation policy on every endpoint, small services, SOLID and dependency inversion (interfaces in `Core.Domain`), rich entities, repository pattern.

### Repository Layout (target)

```
ClippyJobsApi/
  ClippyJobsApi.slnx
  Directory.Build.props
  src/
    ClippyJobs.Api/
    ClippyJobs.Core.Domain/
    ClippyJobs.Core.Application/
    ClippyJobs.Core.Infrastructure/
    ClippyJobs.IdentityProvider/
    ClippyJobs.DbMigrator/
    ClippyJobs.SyntheticData/
    ClippyJobs.FairnessAudit/
    ClippyJobs.Scheduling/
  tests/
    ClippyJobs.Core.Domain.Tests/
    ClippyJobs.Core.Application.Tests/
    ClippyJobs.Api.IntegrationTests/
    ...
ClippyJobsAgent/          # Python service clippyjobs-agent
ClippyJobsApp/            # Angular app
docker-compose.yml
.env.example
```

### Route Prefixes

nginx strips the `/api` prefix (`/api/x` → `http://api:8080/x`). arc42 shows paths as the browser sees them (`/api/public/...`). In the API code, endpoint groups are therefore mapped **without** `/api`:

| As seen by the browser (arc42) | Mapped in `ClippyJobs.Api` | Policy |
|--------------------------------|-----------------------------|--------|
| `/api/public/*` | `/public/*` | anonymous + rate limit |
| `/api/*` (recruiter) | `/job-postings`, `/applications`, … | `Recruiter` |
| `/api/agent/*` | `/agent/*` | `Agent` |

The agent service calls the API directly on the internal network (`http://api:8080/agent/...`), not through nginx.

### Definition of Done (all tasks)

- [ ] Acceptance criteria of the task met.
- [ ] Tests added: unit tests for domain logic (test-first), integration tests for endpoints, component and service tests for the Angular parts.
- [ ] CI green (lint, type checking, tests) once task 02 is merged.
- [ ] No secrets committed. New settings added to `.env.example` and to the configuration table in [arc42 section 7.2](../arc42/07-deployment-view.md#72-configuration-and-secrets).
- [ ] `docker compose up --build` still starts the system.
- [ ] arc42 updated if the architecture changed.
- [ ] Pull request into `test` with a summary and a test plan.

### Task File Structure

Each task file contains: branch, dependencies, arc42 references, goal, scope, a step-by-step recipe split into **API** / **App** / **Agent** parts where relevant, acceptance criteria and tests.
