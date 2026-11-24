# 04 – Database: DbUp and EF Core

| | |
|---|---|
| **Branch** | `feature/database-dbup-efcore` |
| **Depends on** | 03 |
| **Unlocks** | 07 |
| **arc42** | [8.2](../../arc42/08-crosscutting-concepts.md#82-persistence), [7.1](../../arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment), [ADR-004](../../arc42/adr/ADR-004-ef-core-mapping-dbup-migrations.md) |

## Goal
MS SQL runs in Docker, the schema is created by a DbUp console app, and EF Core with repository and unit-of-work abstractions is ready for the first entity.

## Scope
- In: `mssql` and `migrator` compose services, `ClippyJobs.DbMigrator`, `ClippyJobsDbContext`, `IRepository<T>`, `IUnitOfWork`, integration-test base with Testcontainers, `.env.example`.
- Out: business tables (each use-case task adds its own scripts), seeding (task 08).

## Recipe

### API
1. **Domain ports** (`Core.Domain`):
   - `IAggregateRoot` marker, `Entity<TId>` base with identity equality.
   - `IRepository<T> where T : IAggregateRoot` with `GetByIdAsync`, `AddAsync`, `Remove`.
   - `IUnitOfWork` with `SaveChangesAsync`.
   - `IClock` with `UtcNow`.
2. **DbMigrator** (`src/ClippyJobs.DbMigrator`, console):
   - packages: `dbup-sqlserver`, Serilog (via the extension from task 03),
   - `EnsureDatabase.For.SqlDatabase(connectionString)`, then `DeployChanges.To.SqlDatabase(...).WithScriptsEmbeddedInAssembly(...)` for `Scripts/*.sql` in name order, journal table `SchemaVersions`,
   - exit code 0 on success, 1 on failure with the failing script logged,
   - first script `Scripts/0001_create_audit_log.sql` creating `AuditLogEntries` (used by later tasks): `Id`, `Actor`, `Action`, `EntityType`, `EntityId`, `Reason`, `CorrelationId`, `OccurredAt`.
3. **Infrastructure** (`Core.Infrastructure`):
   - packages: `Microsoft.EntityFrameworkCore.SqlServer`,
   - `ClippyJobsDbContext` applying all `IEntityTypeConfiguration<T>` from the assembly, implementing `IUnitOfWork`,
   - generic `EfRepository<T>` as a base for specific repositories,
   - `SystemClock : IClock`,
   - `AddClippyJobsInfrastructure(IServiceCollection, IConfiguration)` registering the DbContext (`ConnectionStrings:ClippyJobs`), repositories and clock.
4. `ClippyJobs.Api` calls `AddClippyJobsInfrastructure`. Add a `/health` endpoint with a DB check (`AddDbContextCheck`), anonymous.
5. **Compose and config**:
   - `mssql` service (`mcr.microsoft.com/mssql/server:2022-latest` pinned to a specific tag), `MSSQL_SA_PASSWORD` from `.env`, volume `mssql-data`, health check with `sqlcmd`,
   - `migrator` service built from `ClippyJobsApi/` with a separate Dockerfile target or `Dockerfile.migrator`, `depends_on: mssql: service_healthy`,
   - `api` gets `ConnectionStrings__ClippyJobs` and `depends_on: migrator: service_completed_successfully`,
   - `.env.example` with all variables (no values for secrets), `.env` in `.gitignore`.
6. **Integration test base** (`ClippyJobs.Api.IntegrationTests`):
   - `Testcontainers.MsSql` fixture: start container, run the DbMigrator's DbUp upgrade in-process, expose the connection string,
   - `ClippyJobsApiFactory : WebApplicationFactory<Program>` using the fixture.
7. **Schema consistency test:** after migrations, for each entity type in the EF model, query `INFORMATION_SCHEMA.COLUMNS` and assert that mapped tables and columns exist. It is trivial now and protects every later task.

## Acceptance Criteria
- [ ] `docker compose up --build` starts `mssql`, runs `migrator` to completion and then starts `api`. `GET /health` returns Healthy.
- [ ] Running the migrator twice is a no-op the second time.
- [ ] Integration tests run against a Testcontainers SQL Server and pass in CI.
- [ ] No connection strings or passwords committed.

## Tests
- Integration: migrations apply on an empty database, the health check passes, the schema consistency test passes.
