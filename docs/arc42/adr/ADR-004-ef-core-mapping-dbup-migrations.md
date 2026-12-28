# ADR-004: EF Core for Mapping, DbUp for Schema Migrations

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Entities must be mapped to MS SQL. The database schema should be explicit, reviewable in pull requests and independent of the ORM model. The API and the IdP share one database server.

## Decision
- EF Core (SQL Server provider) maps entities through `IEntityTypeConfiguration<T>`.
- The schema is created only by SQL scripts executed by DbUp in the `ClippyJobs.DbMigrator` console application. EF Core Migrations are not used.
- One database with two schemas: Core tables in the default schema and IdP tables in the `idp` schema, with separate script folders ([8.2](../08-crosscutting-concepts.md#82-persistence)).
- DbUp scripts contain schema only. Synthetic data is produced by `ClippyJobs.SyntheticData` ([ADR-010](ADR-010-pdf-cv-and-synthetic-data-library.md)), and the demo users are created in code ([ADR-020](ADR-020-demo-users-in-microsoft-identity.md)).
- An integration test verifies that the EF model matches the migrated schema.

## Consequences
- (+) Full control over SQL, readable migrations in code review, migrator run as a job before the API and the IdP start.
- (+) One database server for the demo, while the schemas keep the IdP data separate.
- (−) Risk of drift between the EF model and the schema, mitigated by the integration test. The OpenIddict tables must be scripted by hand from its EF model.
