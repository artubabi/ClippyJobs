# 36 – Own Database Login for the API

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/api-db-login` |
| **Depends on** | 04, 28 |
| **Unlocks** | – (independent of 34 and 35, but it changes some of the same files as 35: do not work on both at the same time, preferably do this one first) |
| **arc42** | [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.2](../../arc42/08-crosscutting-concepts.md#82-persistence), [8.5](../../arc42/08-crosscutting-concepts.md#85-threat-model), [8.11](../../arc42/08-crosscutting-concepts.md#811-auditing) |

## Goal
The API connects to SQL Server with its own login `clippyjobs_api`, which can only read and write the rows of the Core tables. Today it connects as `sa`, the administrator of the whole server: a flaw in the API would expose the password hashes in `idp` and allow changing the audit trail or dropping the database.

## Scope
- In: the login and its permissions, a new password variable, compose, set-up scripts, tests with the new login, arc42.
- Out: the `migrator`, which stays on `sa` because it creates the database, the schemas and the logins; the login of the IdP; a login for people who use SSMS ([README](../../../README.md#database-access)); changing the password of an existing login.

## Permissions

| Object | `clippyjobs_api` may | Reason |
|---|---|---|
| Schema `dbo` | `SELECT`, `INSERT`, `UPDATE`, `DELETE` | The rows of the aggregates. The grant is on the schema, so tables of later migrations are included |
| `dbo.AuditLogEntries` | `SELECT`, `INSERT` | The trail is append-only ([8.11](../../arc42/08-crosscutting-concepts.md#811-auditing)); the code only adds and reads entries. The database now enforces it |
| `dbo.SchemaVersions` | nothing | Only the migrator uses it |
| Schema `idp` | nothing | Data of the IdP |
| Creating, changing or dropping objects, logins, databases | nothing | Only the migrator does this |

These statements were tried on SQL Server 2022 (the image of the compose file) and give exactly the permissions of the table:

```sql
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'clippyjobs_api')
    EXEC (N'CREATE LOGIN clippyjobs_api WITH PASSWORD = N''$ApiDbPassword$'', CHECK_POLICY = OFF');
GO

CREATE USER clippyjobs_api FOR LOGIN clippyjobs_api WITH DEFAULT_SCHEMA = dbo;
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO clippyjobs_api;
DENY UPDATE, DELETE ON dbo.AuditLogEntries TO clippyjobs_api;
DENY SELECT, INSERT, UPDATE, DELETE ON dbo.SchemaVersions TO clippyjobs_api;
GO
```

## Background: what the code does today
Paths are relative to `ClippyJobsApi/` unless they start with another top-level folder.

| Place | Today | Consequence |
|---|---|---|
| `docker-compose.yml`, service `api` | `ConnectionStrings__ClippyJobs` with `User Id=sa` | Changes to the new login |
| `docker-compose.yml`, service `migrator` | A connection string with the same name and `sa` | **Trap:** it must stay as it is |
| `src/ClippyJobs.DbMigrator/Scripts/Idp/0001_create_idp_schema.sql` | Creates `clippyjobs_idp` with the password from a DbUp variable | The pattern to follow |
| `src/ClippyJobs.DbMigrator/DatabaseMigrator.cs` | `Migrate(connectionString, idpDbPassword, log)` | Gets a second password. **Trap:** two neighbouring `string` passwords are easy to swap, so use named arguments or a small record |
| `src/ClippyJobs.DbMigrator/Program.cs` | Ends with exit code 1 when `IDP_DB_PASSWORD` is missing | The same check for the new password |
| `tests/ClippyJobs.TestSupport/SqlServerFixture.cs`, `tests/ClippyJobs.Api.IntegrationTests/ClippyJobsApiFactory.cs` | The API under test uses the administrator connection of the fixture | **Trap:** without a change every test passes even if a permission is missing |
| `tests/ClippyJobs.SyntheticData.Tests/Fairness/AuditHarness.cs` | Runs the fairness audit with the administrator connection | In production the audit runs in the API, so it needs the new login too |

## Recipe

### Migrator (tests first)
1. **Script** `Scripts/Core/0013_create_api_login.sql` (or the next free number) with the statements above. It runs on new and on existing databases; `SchemaVersions` exists by then, because DbUp creates it with the first script.
2. **Password.** Pass `API_DB_PASSWORD` as the DbUp variable `ApiDbPassword`, with the same check in `Program.cs` as for the IdP. Never log it. Adapt all callers of `Migrate`.

### Configuration and scripts
3. **Compose.** `migrator` gets `API_DB_PASSWORD: ${API_DB_PASSWORD:?Set API_DB_PASSWORD in .env (scripts/init-env.sh)}`. `api` uses `User Id=clippyjobs_api;Password=${API_DB_PASSWORD}`; `MSSQL_SA_PASSWORD` disappears from this service.
4. **Set-up.** Add `API_DB_PASSWORD` to `.env.example`, `scripts/init-env.sh` and `scripts/init-env.ps1`, generated like `IDP_DB_PASSWORD`. An existing `.env` is completed by running the script again. Say so in the pull request, because compose refuses to start without the variable.
   - **Trap:** the script of step 1 runs once. Changing `API_DB_PASSWORD` afterwards does not change the login, and the API can no longer sign in. The same is true for `IDP_DB_PASSWORD` today; mention it in arc42 7.2 for both.

### Tests
5. `SqlServerFixture` offers a second connection string for `clippyjobs_api`. `ClippyJobsApiFactory` and `AuditHarness` run the application with it. The set-up and the assertions of the tests keep the administrator connection (`OpenConnection`), and so do the seeding tests, because the seeder runs in the migrator.
6. If a test fails because of a missing permission, find out what the code does before adding a permission. A permission that is not in the table above needs a reason in the pull request.

### Docs
7. arc42: 7.1 (`api`: the login), 7.2 (new variable; `MSSQL_SA_PASSWORD` no longer for `api`), 8.2 (API database access next to the IdP's), 8.5.1 (a threat: a flaw in the API is used to reach the database server or to change the audit trail) with a new entry in 8.5.3, 8.11 (append-only enforced by the database). `docs/analysis/README.md` (baseline, status). No new ADR: the task applies the existing decision for the IdP login to the API. At the end search for `User Id=sa`, `MSSQL_SA_PASSWORD` and `clippyjobs_idp`.

## Acceptance Criteria
- [x] `sa` and `MSSQL_SA_PASSWORD` are used only by `mssql` and `migrator`.
- [x] The system starts on an empty database and on one from before this task; the existing data stays.
- [x] `clippyjobs_api` has exactly the permissions of the table.
- [x] Every API integration test and the fairness audit tests run the application with `clippyjobs_api`.
- [ ] Postings, applications, pipeline changes, a screening run and a fairness audit work as before, and `GET /health` is healthy. *Covered by the integration tests with the new login, and `GET /health` and the public endpoints were checked on the compose stack. Not repeated there: a screening run and a fairness audit with the real model.*
- [x] `scripts/init-env.sh` and `.ps1` add `API_DB_PASSWORD` to an existing `.env` and change no other value.
- [x] The migrator without `API_DB_PASSWORD` ends with exit code 1 and names the variable. No password is in a log.

## Tests
- Integration, next to `Idp_login_cannot_read_core_tables`: as `clippyjobs_api`, reading and adding an audit entry works; updating or deleting one, reading `SchemaVersions`, reading a table in `idp` and creating a table are refused.
- `MigrationTests`: running the migrator again still executes no scripts.
- The existing API and fairness audit tests with the new login.
- By hand: an upgrade of an existing compose installation (run the set-up script, then `docker compose up -d --build`).
