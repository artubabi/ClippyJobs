# ADR-004: EF Core for Mapping, DbUp for Schema Migrations

**Status:** Accepted

## Context
Domain entities must be mapped to MS SQL. The database schema should be explicit, reviewable in pull requests and independent of the ORM model.

## Decision
- EF Core (SQL Server provider) maps Domain entities through `IEntityTypeConfiguration<T>` in `Core.Infrastructure`.
- The schema is created only by SQL scripts executed by DbUp in the `ClippyJobs.DbMigrator` console application. EF Core Migrations are not used.
- DbUp scripts contain schema only. Synthetic data is produced by `ClippyJobs.SyntheticData` (see ADR-010).
- An integration test verifies that the EF model matches the migrated schema.

## Consequences
- (+) Full control over SQL, readable migrations in code review, migrator run as a job before the API starts.
- (−) Risk of drift between the EF model and the schema, mitigated by the integration test.
