# 35 – Demo Users in Microsoft Identity

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/identity-demo-users` |
| **Depends on** | 31, 33 |
| **Unlocks** | 34 (do this task first: the auditor is then one more seeded user) |
| **arc42** | [2.2](../../arc42/02-architecture-constraints.md#22-organisational-constraints), [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.2](../../arc42/08-crosscutting-concepts.md#82-persistence), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [ADR-004](../../arc42/adr/ADR-004-ef-core-mapping-dbup-migrations.md), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md) |

## Goal
Users, their password hashes and their roles are stored in the database in the tables of Microsoft Identity (ASP.NET Core Identity). The database migrator creates the fixed demo users. The password of each demo user is the same as the login. `.env` holds nothing about users any more.

## Decisions (made by the product owner, do not reopen)
- This is a demonstration version: password = login. There is no password setup at the first sign-in, no setup code and no password reset.
- Full Microsoft Identity with its users and roles tables replaces the IdP's own `Users` and `UserRoles` tables.
- Passwords are hashed only by the `PasswordHasher` of Microsoft Identity with its default settings. No custom algorithm, format or parameters.
- The database migrator creates the users with `UserManager`, in code and not from the configuration. This task creates `recruiter` / `recruiter` with the role `Recruiter`; [task 34](34-auditor-role.md) adds the auditor.
- Accounts from before this task are not kept. An old `recruiter` gets the password `recruiter`; an account with any other login is removed.

## Scope
- In: the Identity tables, `UserManager` and `RoleManager` with their stores, the creation of the demo users in the migrator, removal of the user provisioning and of the user variables, set-up scripts, tests, arc42, one ADR.
- Out: changing or resetting a password, user management, lockout, multi-factor sign-in, any change in the app or the API, the clients (they stay in the configuration, as today), the other secrets in `.env`.

## Background: what the code does today
Paths are relative to `ClippyJobsApi/`.

| Place | Today | Consequence |
|---|---|---|
| `src/ClippyJobs.DbMigrator/Scripts/Idp/0002_create_identity_tables.sql` | `idp.Users` (login, hash) and `idp.UserRoles` (user, role name as text) | Replaced by the Identity tables |
| `src/ClippyJobs.IdentityProvider.Application/Provisioning/IdentityProvisioningService.cs` | Writes users, hashes and roles from the configuration at every start | Only the clients remain |
| `src/ClippyJobs.IdentityProvider.Application/Authentication/UserAuthenticationService.cs` | Verifies a dummy hash for an unknown login | **Trap:** `UserManager` does not do this. Without it the response time reveals which logins exist |
| `src/ClippyJobs.IdentityProvider.Infrastructure/Security/IdentityPasswordHasher.cs` | Passes calls to the Identity `PasswordHasher`; the `hash` command uses it | Not needed any more, `UserManager` hashes |
| `src/ClippyJobs.DbMigrator/Program.cs` | Runs the scripts, then creates the synthetic data in code if `SEED_SYNTHETIC_DATA` is set | The place to create the demo users (step 8). It runs at every start of the migrator, so it must be repeatable |
| `tests/ClippyJobs.IdentityProvider.Tests/DomainAgnosticTests.cs` | Forbids `Recruiter` and `Agent` in the IdP projects and in `Scripts/Idp` | The demo users belong to the migrator project, not to the IdP or its scripts; the test stays as it is |
| `tests/ClippyJobs.TestSupport/SqlServerFixture.cs` | Runs only the scripts, not `Program.cs` | Test databases contain no demo users; the tests of the seeder call it themselves |

## Recipe

### Decision record
0. New ADR-020 "Demo users in Microsoft Identity, created by the migrator", listed in arc42 9. It contains the decisions above. Consequences: (+) known tables and API for users and roles; (+) no user data in `.env`, every installation has the same accounts; (−) everyone who reaches the app and knows or guesses a login can sign in, so this version must never hold real data; (−) the migrator depends on the infrastructure of the IdP. Rejected: an SQL script with the users (hashes made by hand and stored in the repository, normalised names and stamps filled by hand, data in a schema script). Add a note to the documents that say otherwise today:
   - ADR-005 (users provisioned from configuration): superseded for users, unchanged for clients.
   - arc42 2.2 (no secrets in the repository): the demo passwords are public by design and are not secrets.

### Database
1. **Schema** `Scripts/Idp/0003_…sql`: drop `idp.UserRoles` and `idp.Users`, create the Identity tables in the schema `idp` with their default names (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` and the claim, login and token tables that `IdentityDbContext` maps) and `uniqueidentifier` keys. Take columns, lengths and indexes from the EF Core model. EF Core Migrations stay unused. The script contains no users.

### Identity provider (application test-first)
2. **Package** `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (MIT) in `IdentityProvider.Infrastructure` only, in the version of the other EF Core packages.
3. **Persistence.** `IdpDbContext` derives from `IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>`, keeps the schema `idp` and calls `base.OnModelCreating`. One extension method registers the `DbContext` for a given connection string and `AddIdentityCore` with roles and the EF Core stores; the IdP and the migrator (step 8) both call it. **Traps:** do not use `AddIdentity`, it also registers cookie sign-in and changes the default authentication scheme. The extension method must not register `IUnitOfWork`: in the migrator it would replace the one of Core, and the synthetic data would not be saved.
4. **Domain and Application.** The Identity types stay in Infrastructure. Domain gets the port `IUserDirectory` with `AuthenticateAsync(login, password, cancellationToken)`, which returns the user's id and role names, or nothing. `TokenService` and `TokenGrantFactory` use it. Remove `User`, `UserRole`, `IUserRepository`, `UserAuthenticationService`, their implementations and mappings, and what nothing else uses afterwards (check `EfRepository` and `IUnitOfWork`).
5. **Implementation** in Infrastructure with `UserManager`: find the user, check the password, read the roles. An unknown login verifies a dummy hash with the hasher of `UserManager` and gives the same `invalid_grant` as a wrong password. The token does not change: `sub` is the user's id, one `role` claim per role.
6. **Provisioning.** Remove the users from `ProvisioningPlan`, `IdentityProvisioningService` and `IdpOptions`. Clients stay.
7. **Command.** Remove the `hash` command, `PasswordHashService`, `IPasswordHasher` and `IdentityPasswordHasher`: only `UserManager` hashes passwords now. `generate-key` stays.

### Migrator
8. **Demo users.** `DemoUserSeeder` in `ClippyJobs.DbMigrator` holds the list of demo users (login and role; here only `recruiter` with `Recruiter`). It runs after the scripts succeeded, always, independent of `SEED_SYNTHETIC_DATA`. With `RoleManager` and `UserManager` it creates what is missing: the role, the user with the login as password, the membership. It never changes the password of an existing user.
   - **Trap:** `UserManager` and `RoleManager` do not throw. Check every `IdentityResult`; a failure is logged without the password and ends the migrator with exit code 1, so the IdP does not start.
   - **Trap:** the default password rules refuse `recruiter`. Turn off the required upper-case letter, digit and special character in the migrator only. This does not change the hashing.
9. **Project and image.** The migrator references `ClippyJobs.IdentityProvider.Infrastructure` and uses its own connection string. Add the new project and the projects it references to both `COPY` blocks of `Dockerfile.migrator`, otherwise only the image build fails.

### Configuration and scripts
10. Remove `RECRUITER_LOGIN`, `RECRUITER_PASSWORD_HASH` and `RECRUITER_PASSWORD` from `docker-compose.yml`, `.env.example`, `scripts/init-env.sh` and `scripts/init-env.ps1`, with the functions that nothing else uses. The scripts no longer build the IdP image to compute a hash. At the end they print the demo sign-in `recruiter` / `recruiter`. Old lines in an existing `.env` have no effect; the README says that they can be deleted.

### Docs
11. arc42: 2.1 (authentication), 2.2, 3 (user management), 5.4, 7.1 (`idp` and `migrator` services), 7.2, 7.3, 8.2, 8.3, 8.5 (threat: known demo passwords), 9, 11.2 (D1). README (prerequisites, set-up, and how to sign in, see step 12), `docs/demo.md` (part 2: link to the README section; part 6: the demo user in the commands instead of `.env`), `docs/analysis/README.md` (baseline, status). At the end search for `RECRUITER_LOGIN`, `RECRUITER_PASSWORD`, `PASSWORD_HASH`, `-- hash`, `UserRoles` and `Idp__Users`; earlier task files keep their history.
12. **How to sign in (README).** Today the README only points to the credentials printed by `scripts/init-env.sh`. Add a short section "Sign in" with the address of the sign-in page and a table of the demo users (login, password, role, what the user can do), and the note that the password is the same as the login because this is a demonstration version. This section is the only place that lists the demo users: the table of addresses in the README, `docs/demo.md` and arc42 link to it.

## Acceptance Criteria
- [x] After `docker compose up` on an empty database, `recruiter` / `recruiter` signs in and opens the recruiter panel. No step for the user is needed.
- [x] Users, password hashes and roles are in the `AspNet*` tables of the schema `idp`; `idp.Users` and `idp.UserRoles` do not exist.
- [x] On a database from before this task the migration succeeds, `recruiter` signs in with the password `recruiter`, and an account with another login no longer exists.
- [x] Running the migrator again changes no user, role or password hash, with and without `SEED_SYNTHETIC_DATA`.
- [x] No password hash is in the repository.
- [x] No user login, password or hash is in `docker-compose.yml`, `.env.example` or the environment of a container.
- [x] An unknown login and a wrong password give the same answer, and each verifies exactly one hash.
- [ ] The API, the MCP server, the assistant and the agent work without a code change. *No code of them changed, their tests pass, and the API was checked signed in on the compose stack. Not checked there: an assistant answer and a screening run, which need the real model.*
- [x] The IdP projects and `Scripts/Idp` still contain no role names of the application.
- [x] The README says where and how to sign in, with the login and password of every demo user.
- [x] The set-up from the README works from scratch in bash and in PowerShell. *Checked in parts: both scripts on a new `.env`, the migrator image on an empty database, and an upgrade of the compose stack.*

## Tests
- Application: `TokenService` and `TokenGrantFactory` with a fake `IUserDirectory` (success, failure, several roles); provisioning handles only clients.
- Migrator (SQL Server): the seeder on an empty database, a second run that changes nothing, a missing role membership that is added again, a failed `IdentityResult` (exit code 1, no password in the log), the synthetic data still saved when both run.
- IdP integration (SQL Server): after the seeder ran, every demo user signs in with password = login and gets the `role` claim; the identical failure and the one hash verification; the migration on a database with an old `recruiter` and an old user with another login; model and schema match (existing test); restart of the host changes no user.
- `IdpFactory` provisions `alice` through the configuration today: create the user and the roles `Operator` and `Reviewer` with `UserManager` and `RoleManager` instead. `UserManager` checks the Identity password rules when it creates a user, so the test password must meet them.
- Update `ApiLayeringTests`, the tests of the `hash` command and the Domain and Application tests of the removed types.
