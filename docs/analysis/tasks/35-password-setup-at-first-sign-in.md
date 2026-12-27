# 35 – Password Setup at the First Sign-in

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/password-setup` |
| **Depends on** | 31, 33 |
| **Unlocks** | 34 (do this task first, so that no password variables are added for the auditor) |
| **arc42** | [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [5.5](../../arc42/05-building-block-view.md#55-level-2--clippyjobsapp), [6.1](../../arc42/06-runtime-view.md#61-recruiter-sign-in), [7.2](../../arc42/07-deployment-view.md#72-configuration-and-secrets), [8.3](../../arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [8.4.4](../../arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md) |

## Goal
Every user (the recruiter now, the auditor with [task 34](34-auditor-role.md)) chooses their own password in the browser at the first sign-in. Neither the password nor its hash is in `.env`, in the compose file or in any other configuration. The hash exists only in the `idp` schema of the database.

## Scope
- In: users provisioned without a password, a one-time setup code, an endpoint and a page to set the password, the same way to reset a forgotten password, removal of the password variables, the set-up scripts, tests, arc42, one ADR.
- Out: changing the password while signed in (use a new setup code), e-mail, multi-factor sign-in, user management in the UI, revoking issued tokens (they stay valid until they expire, as today), the other secrets in `.env` (database, signing key, client secrets, service keys).

## Decision: a one-time setup code
An account without a password must not belong to whoever opens the page first: the app is reachable by everyone who reaches its host port, and the account sees all candidates. The person setting the password therefore proves access to the server with a one-time code:

```bash
docker compose exec idp dotnet ClippyJobs.IdentityProvider.Api.dll setup-code <login>
```

| Property | Rule |
|---|---|
| Value | At least 128 random bits from a cryptographic generator, written in groups that are easy to copy |
| Storage | Only its hash, in the user's row. The code is printed once, to the terminal of the command |
| Lifetime | 60 minutes, one use. A new code replaces the old one |
| Existing password | Keeps working until the code is used, so issuing a code locks nobody out |

Rejected alternatives, for the ADR:
- **First visitor sets the password:** anyone on the network can take over the account.
- **A generated first password or code written to the log:** the log files keep it for 30 days ([ADR-009](../../arc42/adr/ADR-009-serilog-console-and-daily-file.md)).
- **A setup code in `.env`:** a sign-in secret in the environment again.

## User flow
1. `docker compose up` creates the account without a password. The operator runs the command above and gives the code to the user.
2. The sign-in page has the link "First sign-in or forgotten password". It is always visible, because the page must not reveal which accounts have no password.
3. The user enters login, setup code and the new password twice. The app sets the password, signs the user in with it and opens their home page.
4. For a forgotten password the operator issues a new code and the user repeats step 3.

## Background: what the code does today
Paths are relative to `ClippyJobsApi/src/`.

| Place | Today | Consequence |
|---|---|---|
| `ClippyJobs.IdentityProvider.Application/Provisioning/IdentityProvisioningService.cs` | Writes the hash from the configuration into the user **at every start** | **Trap:** if this stays, each restart of the IdP overwrites the password the user chose |
| `ClippyJobs.IdentityProvider.Domain/Users/User.cs`, `idp.Users.PasswordHash` | Required, `NOT NULL` | Must allow "no password yet" |
| `ClippyJobs.IdentityProvider.Application/Authentication/UserAuthenticationService.cs` | Verifies a dummy hash for an unknown login, so the response time tells nothing | **Trap:** a user without a password must take the same path, otherwise the time reveals unclaimed accounts |
| `ClippyJobs.IdentityProvider.Api/IdpCommands.cs` | `hash` and `generate-key` run without a database and before the host is built | `setup-code` needs the database and the configuration of the container |
| `scripts/init-env.sh`, `.ps1` | Generate the password and hash it with the IdP image | This part disappears |
| `docs/demo.md` part 6 | Reads `RECRUITER_PASSWORD` from `.env` | Must ask for it |

`DomainAgnosticTests` forbids role names of the application in the IdP projects and scripts, also in comments. Write "user" and "login" there.

## Recipe

### Decision record
0. New ADR-020 "Users set their password with a one-time setup code", listed in arc42 9: the decision and the rejected alternatives above. Consequences: (+) no sign-in secret in configuration, the operator never knows a user's password; (−) one manual step after the first start; (−) removing the database volume removes the passwords, so the step is repeated.

### Identity provider (domain and application test-first)
1. **Migration** `Scripts/Idp/0003_…sql`: `PasswordHash` becomes nullable; add `SetupCodeHash NVARCHAR(512) NULL`, `SetupCodeExpiresAt DATETIMEOFFSET NULL` and a `ROWVERSION` concurrency token, so that two requests cannot both use one code. Existing hashes stay: a user who has a password keeps it.
2. **Domain.** `User` is created with login and roles only. New behaviour: `HasPassword`, `IssueSetupCode(hash, expiresAt)` and `SetPassword(...)`, which checks code and expiry, stores the new hash and clears the code. `VerifyPassword` is false without a password. Remove `ChangePasswordHash`. The code is hashed and verified through the existing `IPasswordHasher`; the clock is the registered `TimeProvider`.
3. **Password rule** (one place in Domain): 12 to 128 characters, not equal to the login ignoring case, no composition rules. Spaces and every Unicode character are allowed, and nothing is trimmed.
4. **Provisioning.** Remove `PasswordHash` from `UserProvisioning` and `IdpUserOptions`. A missing user is created without a password. For an existing user only the roles are replaced; password and setup code are never touched.
5. **Authentication.** A user without a password gets the same `invalid_grant` as a wrong password, after the dummy hash was verified.
6. **Use cases** in Application, one service each as in [task 31](31-idp-endpoints-and-commands.md): issue a setup code for a login; set a password with a code. The second checks the password rule first, so a refused password does not use up the code. Unknown login, no code, wrong, expired and used code all give the same answer, and an unknown login or missing code still verifies a dummy hash.
7. **Command** `setup-code <login>`: uses the configuration of the container and the application services without starting the web host or the provisioning. The code goes to standard output, everything else to standard error. An unknown login ends with exit code 1. Remove the `hash` command and `PasswordHashService`.
8. **Endpoint** `POST /account/password` (browser: `/idp/account/password`, already forwarded by nginx and the dev proxy), anonymous, with the strict `Token` rate limit per client IP:

   | Body `{ login, setupCode, newPassword }` | Answer |
   |---|---|
   | Password set | `204` |
   | Password breaks the rule | `422 password_setup.invalid_password` with codes per field |
   | Any problem with login or code, or a lost race | `400 password_setup.invalid_code` |

   Errors use the shared handler ([8.7](../../arc42/08-crosscutting-concepts.md#87-error-handling)). The endpoint returns no token; the app signs in afterwards.
9. **Logging.** Log that a code was issued and that a password was set, with the login. Never log the code, the password, a hash or the request body.

### Configuration and scripts
10. Remove `RECRUITER_PASSWORD_HASH` and `RECRUITER_PASSWORD` from `docker-compose.yml`, `.env.example` and both scripts, with the hash and password functions that nothing else uses. `RECRUITER_LOGIN` stays: it is not a secret and names the account to create. At the end the scripts print the `setup-code` command instead of a password.
11. **Existing installations.** The scripts do not delete lines from `.env`. When they find one of the two old variables they print that it is unused and should be deleted, without its value. The README tells the user to delete them and, because the old password was stored in plain text, to set a new one with a setup code.

### App
Use the `frontend-design` skill ([`CLAUDE.md`](../../../CLAUDE.md#frontend)).

12. **Page** `/set-password`, public and independent of any role, in `features/set-password/`: login, setup code, new password, repeated password, and a short explanation of where the code comes from. `autocomplete` is `username`, `one-time-code` and `new-password`. The two passwords are compared in the app; the rule is checked by the IdP and shown at the field.
13. **After success** the app calls `AuthService.login` and opens the same page as a normal sign-in. If only this sign-in fails (for example `429`), show that the password was set and link to the sign-in page. Keep the code and passwords in the form only: not in the URL, in storage or in a log.
14. **Sign-in page:** the link of the user flow, always visible. A failed sign-in keeps its generic message.
15. **Texts and error codes** in `en.json` and `pl.json`.

### Docs
16. arc42: 5.4 (elements, commands, endpoint), 5.5, 6.1 (add the password setup), 7.2, 8.3, 8.4.4 (what the `Token` limit covers), 8.5 (threats: account take-over before the first sign-in), 9, 10.2 (QS-12, the set-up time), 11.2 if D1 mentions the password. README (set-up, sign-in, forgotten password), `docs/demo.md` part 6 (`read -rs RECRUITER_PASSWORD`), `docs/analysis/README.md` (baseline, status). Search for `PASSWORD_HASH`, `RECRUITER_PASSWORD` and `-- hash` at the end; earlier task files keep their history.

## Acceptance Criteria
- [ ] On an empty database the user sets a password with a setup code and is signed in. Without a code nobody can set one.
- [ ] Neither a password nor a password hash is in `.env.example`, `docker-compose.yml`, the scripts or the environment of any container.
- [ ] The chosen password still works after `docker compose restart idp` and after `docker compose up -d --build`.
- [ ] A code works once, for 60 minutes and for its own login only. A new code makes the previous one useless.
- [ ] The answers to an unknown login, an account without a password and a wrong password are identical, and each verifies exactly one hash.
- [ ] A user who had a password before this task can still sign in with it, and can replace it with a setup code.
- [ ] No code, password or hash appears in the console output or log files of the IdP.
- [ ] The set-up from the README works from scratch in bash and in PowerShell.

## Tests
- Domain: the password rule (11, 12, 128 and 129 characters, equal to the login, spaces, Unicode), issue, use, expiry at the limit, second use, replacement of a code, no password yet.
- Application: provisioning creates a user without a password and keeps password and code of an existing one while replacing roles; the identical failure and the one hash verification for each failure case; a refused password leaves the code usable.
- IdP integration (SQL Server): the migration on a database with an existing user, setting a password and signing in, two parallel uses of one code (one succeeds), the rate limit, error codes, restart of the host, the command (code on standard output, exit code for an unknown login), logs without secrets. `IdpFactory` provisions its test user through the configuration hash today: give it a password through the application service, not through a test-only setting.
- Angular: the form (required, passwords differ, field errors, generic code error, `429`), automatic sign-in and its failure, the link, both translation files.
