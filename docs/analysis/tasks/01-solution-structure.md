# 01 – Solution Structure

| | |
|---|---|
| **Branch** | `feature/solution-structure` |
| **Depends on** | – |
| **Unlocks** | 02, 03 |
| **arc42** | [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [2.4](../../arc42/02-architecture-constraints.md#24-conventions), [ADR-001](../../arc42/adr/ADR-001-modular-core-clean-architecture.md) |

## Goal
Restructure the .NET solution into the target layout with Core layers and test projects, so that every later task has a place to put its code.

## Scope
- In: project skeletons, project references, shared build settings, test projects, Dockerfile and compose updates, `CLAUDE.md` layout section.
- Out: any business logic, database, authentication.

## Recipe

### API
1. Inside `ClippyJobsApi/`, create `src/` and `tests/`.
2. Move `ClippyJobsApi/ClippyJobsApi/` to `src/ClippyJobs.Api/` and rename the project to `ClippyJobs.Api` (csproj name, root namespace, assembly name). Keep `Program.cs` minimal.
3. Create class libraries (`net10.0`):
   - `src/ClippyJobs.Core.Domain` – no package references.
   - `src/ClippyJobs.Core.Application` → references `Core.Domain`.
   - `src/ClippyJobs.Core.Infrastructure` → references `Core.Domain`, `Core.Application`.
4. `ClippyJobs.Api` references `Core.Application` and `Core.Infrastructure`.
5. Add `ClippyJobsApi/Directory.Build.props`:
   - `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true`.
6. Add `ClippyJobsApi/.editorconfig` with C# style rules (file-scoped namespaces, primary constructors preferred, `var` usage).
7. Create test projects (xUnit):
   - `tests/ClippyJobs.Core.Domain.Tests` → `Core.Domain`
   - `tests/ClippyJobs.Core.Application.Tests` → `Core.Application`
   - `tests/ClippyJobs.Api.IntegrationTests` → `ClippyJobs.Api` (with `Microsoft.AspNetCore.Mvc.Testing`)
8. Add an architecture test in `Core.Domain.Tests` (e.g. NetArchTest) asserting that `Core.Domain` has no dependency on EF Core, ASP.NET Core or other Core projects.
9. Add a smoke integration test: `WebApplicationFactory<Program>` → `GET /` returns 200. Make `Program` visible to tests (`public partial class Program;`).
10. Register all projects in `ClippyJobsApi.slnx`.
11. Update `ClippyJobsApi/Dockerfile`: restore and publish `src/ClippyJobs.Api/ClippyJobs.Api.csproj` (copy `Directory.Build.props` and csproj files of referenced projects before restore), entry point `ClippyJobs.Api.dll`.
12. Update the repository layout section in `CLAUDE.md`.

## Acceptance Criteria
- [ ] `dotnet build ClippyJobsApi/ClippyJobsApi.slnx` succeeds with zero warnings.
- [ ] `dotnet test ClippyJobsApi/ClippyJobsApi.slnx` runs the architecture test and the smoke test, both green.
- [ ] `docker compose up --build` starts the API and `GET http://localhost:5000/` responds.
- [ ] Project references follow the dependency diagram in arc42 5.1.

## Tests
- Architecture test for `Core.Domain` independence.
- Smoke integration test.
