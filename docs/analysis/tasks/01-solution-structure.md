# 01 – Solution Structure

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/solution-structure` |
| **Depends on** | – |
| **Unlocks** | 02, 03 |
| **arc42** | [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [2.1](../../arc42/02-architecture-constraints.md#21-technical-constraints), [2.4](../../arc42/02-architecture-constraints.md#24-conventions), [ADR-001](../../arc42/adr/ADR-001-modular-core-clean-architecture.md) |

## Goal
Restructure the .NET solution into the [target layout](../README.md#repository-layout-target) with Core layers and test projects, so that every later task has a place to put its code.

## Scope
- In: project skeletons, project references, shared build settings, test projects, Dockerfile and compose updates.
- Out: any business logic, database, authentication, IdP projects (task 06).

## Recipe

### API
1. Inside `ClippyJobsApi/`, create `src/` and `tests/`.
2. Move `ClippyJobsApi/ClippyJobsApi/` to `src/ClippyJobs.Api/` and rename the project to `ClippyJobs.Api` (csproj name, root namespace, assembly name). Keep `Program.cs` minimal.
3. Create class libraries (`net10.0`) following the dependency diagram in arc42 5.1:
   - `src/ClippyJobs.Core.Domain` with no package references,
   - `src/ClippyJobs.Core.Application`, referencing `Core.Domain`,
   - `src/ClippyJobs.Core.Infrastructure`, referencing `Core.Application`.
4. `ClippyJobs.Api` references **only** `Core.Infrastructure`. `Application` and `Domain` come transitively.
5. Add `ClippyJobsApi/Directory.Build.props`:
   - `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, `AnalysisLevel=10.0-recommended`, `EnforceCodeStyleInBuild=true`.
6. Add `ClippyJobsApi/.editorconfig` with C# style rules (file-scoped namespaces, primary constructors preferred, `var` usage).
7. Create test projects (xUnit, assertions with xUnit `Assert` or another free library such as Shouldly; not FluentAssertions ≥ 8):
   - `tests/ClippyJobs.Core.Domain.Tests` → `Core.Domain`
   - `tests/ClippyJobs.Core.Application.Tests` → `Core.Application`
   - `tests/ClippyJobs.Api.IntegrationTests` → `ClippyJobs.Api` (with `Microsoft.AspNetCore.Mvc.Testing`)
8. Add an architecture test in `Core.Domain.Tests` (NetArchTest, MIT) asserting that `Core.Domain` has no dependency on EF Core, ASP.NET Core or other Core projects. Since NetArchTest only sees types, also assert that `Core.Domain.csproj` has no `PackageReference` or `ProjectReference`.
9. Add a smoke integration test: `WebApplicationFactory<AssemblyMarker>` → `GET /` returns 200. Use a public `AssemblyMarker` type in `ClippyJobs.Api` as the entry point anchor, so `Program` stays free of `partial` declarations.
10. Register all projects in `ClippyJobsApi.slnx`.
11. Update `ClippyJobsApi/Dockerfile`: restore and publish `src/ClippyJobs.Api/ClippyJobs.Api.csproj` (copy `Directory.Build.props` and csproj files of referenced projects before restore), entry point `ClippyJobs.Api.dll`.

## Acceptance Criteria
- [ ] `dotnet build ClippyJobsApi/ClippyJobsApi.slnx` succeeds with zero warnings.
- [ ] `dotnet test ClippyJobsApi/ClippyJobsApi.slnx` runs the architecture test and the smoke test, both green.
- [ ] `docker compose up --build` starts the API and `GET http://localhost:5000/` responds.
- [ ] Project references follow the dependency diagram in arc42 5.1.

## Tests
- Architecture test for `Core.Domain` independence.
- Smoke integration test.
