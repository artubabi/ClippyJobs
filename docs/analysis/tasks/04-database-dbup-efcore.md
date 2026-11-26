# 04 – Database, EF Core and Auditing

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/database-dbup-efcore` |
| **Depends on** | 03 |
| **Unlocks** | 06 |
| **arc42** | [8.2](../../arc42/08-crosscutting-concepts.md#82-persistence), [8.11](../../arc42/08-crosscutting-concepts.md#811-auditing), [7.1](../../arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [ADR-004](../../arc42/adr/ADR-004-ef-core-mapping-dbup-migrations.md), [ADR-013](../../arc42/adr/ADR-013-audit-trail-ef-core-interceptor.md) |

## Goal
MS SQL runs in Docker. The schema is created by a DbUp console app with separate Core and `idp` script folders. EF Core with repository and unit-of-work abstractions and the automatic audit interceptor is ready for the first entity.

## Scope
- In: `mssql` and `migrator` compose services, `ClippyJobs.DbMigrator`, `ClippyJobsDbContext`, `IRepository<T>`, `IUnitOfWork`, `AuditLogEntry`, audit interceptor, `ICurrentActorAccessor`, integration-test base with Testcontainers, `.env.example`.
- Out: business tables (each use-case task adds its own scripts), IdP tables (task 06), seeding (task 08).

## Recipe

### API
1. **Domain ports** (`Core.Domain`):
   - `IAggregateRoot` marker, `Entity<TId>` base with identity equality (aggregates use client-generated `Guid` ids).
   - `IRepository<T> where T : IAggregateRoot` with `GetByIdAsync(Guid)`, `AddAsync`, `Remove`.
   - `IUnitOfWork` with `SaveChangesAsync`.
   - `IClock` with `UtcNow`.
   - `Auditing/AuditLogEntry`, the `Actor` value (`Candidate`/`Recruiter`/`Agent`/`System`), `IHasAuditReason` (`string? AuditReason`) and `ICurrentActorAccessor` (`Actor Current`).
2. **DbMigrator** (`src/ClippyJobs.DbMigrator`, console):
   - packages: `dbup-sqlserver`, Serilog (via the extension from task 03),
   - `EnsureDatabase.For.SqlDatabase(connectionString)`, then `DeployChanges.To.SqlDatabase(...).WithScriptsEmbeddedInAssembly(...)` for `Scripts/Core/*.sql` and `Scripts/Idp/*.sql` (name order, folder as a prefix), journal table `SchemaVersions`,
   - exit code 0 on success, 1 on failure with the failing script logged,
   - first scripts: `Scripts/Core/0001_create_audit_log.sql` (`AuditLogEntries`: `Id`, `Actor`, `Action`, `EntityType`, `EntityId`, `Reason`, `CorrelationId`, `OccurredAt`) and `Scripts/Idp/0001_create_idp_schema.sql` (`CREATE SCHEMA idp` and a login/user with rights only on that schema; the login password is injected from `IDP_DB_PASSWORD` through a DbUp variable).
3. **Infrastructure** (`Core.Infrastructure`):
   - packages: `Microsoft.EntityFrameworkCore.SqlServer`,
   - `ClippyJobsDbContext` applying all `IEntityTypeConfiguration<T>` from the assembly, implementing `IUnitOfWork`,
   - generic `EfRepository<T>` as a base for specific repositories,
   - `SystemClock : IClock`,
   - `AuditSaveChangesInterceptor : SaveChangesInterceptor` implementing arc42 8.11 (one entry per changed aggregate, action text with the changed properties, reason from `IHasAuditReason`, actor from `ICurrentActorAccessor`, correlation id from `ICorrelationIdAccessor`, timestamp from `IClock`; `AuditLogEntry` itself is skipped),
   - `CurrentActorAccessor` with `IHttpContextAccessor`: `Recruiter`/`Agent` from the role claim, `Candidate` for anonymous requests, `System` when there is no HTTP context,
   - `AddClippyJobsInfrastructure(IServiceCollection, IConfiguration)` registering the DbContext (`ConnectionStrings:ClippyJobs`) with the interceptor, repositories, clock and actor accessor.
4. `ClippyJobs.Api` calls `AddClippyJobsInfrastructure`. Add a `/health` endpoint with a DB check (`AddDbContextCheck`), anonymous.
5. **Compose and config**:
   - `mssql` service (`mcr.microsoft.com/mssql/server:2022-latest` pinned to a specific tag), `MSSQL_SA_PASSWORD` from `.env`, volume `mssql-data`, health check with `sqlcmd`,
   - `migrator` service built from `ClippyJobsApi/Dockerfile.migrator`, `depends_on: mssql: service_healthy`,
   - `api` gets `ConnectionStrings__ClippyJobs` and `depends_on: migrator: service_completed_successfully`,
   - `.env.example` with all variables (no values for secrets), `.env` in `.gitignore`.
6. **Integration test base** (`ClippyJobs.Api.IntegrationTests`):
   - `SqlServerFixture` (`Testcontainers.MsSql`, in the shared `ClippyJobs.TestSupport` project): start the container, run the DbMigrator's DbUp upgrade in-process, expose the connection string,
   - `ClippyJobsApiFactory : WebApplicationFactory<AssemblyMarker>` owning the fixture (it also adds the test endpoints of task 03). All integration tests share one factory through the `Api` collection.
   - Docker daemons older than API 1.44 (e.g. Docker 24) need `DOCKER_API_VERSION=1.43` when running the tests locally.
7. **Schema consistency test:** after migrations, for each entity type in the EF model, query `INFORMATION_SCHEMA.COLUMNS` and assert that mapped tables and columns exist. It is trivial now and protects every later task.
8. **Interceptor test:** a test-only entity (in the test project with its own table created in the test) is changed and saved, and the test asserts the `AuditLogEntry` contents for each actor.

## Acceptance Criteria
- [x] `docker compose up --build` starts `mssql`, runs `migrator` to completion and then starts `api`. `GET /health` returns Healthy.
- [x] The `idp` schema exists after migration.
- [x] Running the migrator twice is a no-op the second time.
- [x] Saving a changed aggregate writes an `AuditLogEntry` in the same transaction, with the correct actor and correlation id.
- [x] Integration tests run against a Testcontainers SQL Server and pass in CI.
- [x] No connection strings or passwords committed.

## Tests
- Integration: migrations apply on an empty database, health check, schema consistency test, interceptor test.
- Unit: `CurrentActorAccessor` role mapping (`ClippyJobs.Core.Infrastructure.Tests`), `Entity` equality and `AuditLogEntry` (`Core.Domain.Tests`).
