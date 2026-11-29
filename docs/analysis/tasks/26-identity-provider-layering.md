# 26 – Identity Provider Layering and Common Libraries

[← Back to task list](../README.md)

| | |
|---|---|
| **Branch** | `feature/idp-layering` |
| **Depends on** | 18 |
| **Unlocks** | – |
| **arc42** | [2.4](../../arc42/02-architecture-constraints.md#24-conventions), [5.1](../../arc42/05-building-block-view.md#51-level-1--system-containers), [5.4](../../arc42/05-building-block-view.md#54-level-2--clippyjobsidentityprovider), [ADR-001](../../arc42/adr/ADR-001-modular-core-clean-architecture.md), [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md) |

## Goal
The identity provider follows the same architectural patterns as Core: Domain, Application and Infrastructure layers, small services, the repository pattern and a unit of work. What both need lives in shared libraries organised like NuGet packages: `ClippyJobs.Common.Abstractions` (contracts, no packages) and `ClippyJobs.Common` (implementations, the renamed `ClippyJobs.Hosting`). The IdP uses them instead of depending on Core.

## Scope
- In: the new `ClippyJobs.Common.Abstractions` project, the rename of `ClippyJobs.Hosting` to `ClippyJobs.Common`, new IdP `.Domain` and `.Application` projects, a re-cut `.Infrastructure`, a thin `.Api`, tests per layer, Dockerfiles, solution, arc42, one ADR.
- Out: **no change of behaviour** (token endpoint, errors, timing, database schema, configuration keys, console helpers), no change to the content of the hosting code (Serilog, correlation id, error handling, rate limiting, forwarded headers), only its project name and namespace, no shared EF repository base or shared audit trail (the IdP gets its own small repository base), no new IdP features.

## Background
arc42 5.4 already states that the IdP "follows the same layering as Core" with `IdentityProvider.Domain` (`User`, `IUserRepository`) and `.Application` (credential validation, claims), and that those projects are added "only when they carry real logic. A minimal start is Api + Infrastructure." The code stayed at the minimal start, and by now there is logic in the wrong place:
- `Infrastructure/Users/IdpUser` is the entity,
- `UserCredentialValidator` and `TokenClaimsFactory` are application logic that use `IdpDbContext` and OpenIddict directly,
- `IdentityProvisioner` queries the `DbContext` instead of a repository,
- `IdpUserRole`, `ClientRoles` and the options live in Infrastructure,
- there is no repository, unit of work or service layer, and `TokenEndpoint` calls these classes directly.

The conventions that are not met are in [2.4](../../arc42/02-architecture-constraints.md#24-conventions): *Core split* (same layering for other hosts), *Dependency inversion* and *Repository pattern*. The IdP must stay **domain-agnostic** (users and clients with role names only, [ADR-005](../../arc42/adr/ADR-005-openiddict-idp-jwt-roles.md)) and must not reference Core.

## Recipe

### Decision record
1. New ADR: shared libraries in the NuGet **abstractions + implementation** style (as `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.Logging`):
   - `ClippyJobs.Common.Abstractions`: contracts and base types, **no packages**, referenced by every Domain and Application layer,
   - `ClippyJobs.Common`: implementations for hosts, with packages (the former `ClippyJobs.Hosting`), referenced by hosts and Infrastructure projects, never by Domain or Application.
   Rejected: one single `Common` project (Domain would get Serilog and ASP.NET Core packages and break the rule that Domain depends on nothing), feature packages per concern (`Common.Hosting`, `Common.Persistence`, ... too many projects for the size of the system, can be split later because namespaces stay), and sharing an EF repository base (it would need an EF Core package, so the IdP gets its own small one). Add it to the list in arc42 9.

### Common libraries
2. **`ClippyJobs.Common.Abstractions`** (net10.0, no package references). Move from `Core.Domain` without changing their code, adjusting only the namespace (`ClippyJobs.Common.Abstractions` and `ClippyJobs.Common.Abstractions.Exceptions`):
   - `Entity<T>`, `IAggregateRoot`, `IAggregateMember`, `IRepository<T>`, `IUnitOfWork`, `IClock`, `ConcurrencyConflictException`, `UniqueConstraintViolationException`,
   - `FriendlyException`, `NotFoundException`, `ConflictException`, `ValidationFailedException`, `FieldErrorCollector`.
   Before moving each type check that it does not mention a Core concept. Anything that does stays in Core.
3. **Rename `ClippyJobs.Hosting` to `ClippyJobs.Common`** (project, folder, `RootNamespace`, and `ClippyJobs.Hosting.Tests` to `ClippyJobs.Common.Tests`). Content, folders and public API stay (`ErrorHandling`, `RateLimiting`, `Correlation`, the Serilog and forwarded-headers extensions), only the namespace changes (`ClippyJobs.Hosting.*` to `ClippyJobs.Common.*`). `ClippyJobs.Common` references nothing else of the system (`Common.Abstractions` only if it needs a type from it). Do the rename in its own commit (`git mv`), so history follows the files.
4. `Core.Domain` references `Common.Abstractions` (and still no package). Update the namespaces in all projects and tests (about 90 files use the moved types, 32 use the hosting namespace): a mechanical change, no behaviour change. Tests that only cover a moved type move to a new `ClippyJobs.Common.Abstractions.Tests` project, the others stay where they are.
5. Update `ClippyJobsApi.slnx`, all project references and every Dockerfile that copies project files (`Dockerfile`, `Dockerfile.idp`, `Dockerfile.migrator`, `Dockerfile.audit`; the last one was removed by [task 28](28-fairness-audits-in-web-app.md)), so both libraries are restored and built before their dependants.

### Identity provider (domain tests first)
6. **`ClippyJobs.IdentityProvider.Domain`** (references `Common.Abstractions` only):
   - `User` (aggregate root, rename of `IdpUser`) and `UserRole`, with `ChangePasswordHash` and `ReplaceRoles` as today,
   - `User.VerifyPassword(password, IPasswordHasher)` (the port, see below), so credential verification is a domain behaviour as in arc42 5.4,
   - ports: `IUserRepository : IRepository<User>` with `GetByLoginAsync`, `IPasswordHasher` (`Hash`, `Verify`), `IClientDirectory` (`GetRolesAsync(clientId)`, `UpsertAsync(Client)`) and the value type `Client` (client id, secret, role names).
   Names stay generic: no "recruiter" or "agent".
7. **`ClippyJobs.IdentityProvider.Application`** (references Domain, no EF Core and no OpenIddict). One small service per use case:
   - `UserAuthenticationService.AuthenticateAsync(login, password)`: loads the user through `IUserRepository`, verifies the password and, for an unknown login, still verifies against a dummy hash (the timing rule of arc42 5.4, covered by a test),
   - `ClientTokenService`: roles of a client through `IClientDirectory`,
   - `TokenGrantFactory`: builds a neutral `TokenGrant` (subject, role names, lifetime, audience) from the token options. This replaces the claims building of `TokenClaimsFactory`,
   - `IdentityProvisioningService.ProvisionAsync(plan)`: idempotent upsert of users (through `IUserRepository` and `IUnitOfWork`) and clients (through `IClientDirectory`) from a `ProvisioningPlan`. Entries removed from the configuration are not deleted, as today.
   The OpenIddict-specific `ClaimsPrincipal` (claims, destinations, audiences, lifetime) is created in the Api project from a `TokenGrant`, because it is protocol detail.
8. **`ClippyJobs.IdentityProvider.Infrastructure`** (references Application): `IdpDbContext` implementing `IUnitOfWork`, a small `EfRepository<T>` of its own and `UserRepository`, the EF configurations (mapping of private fields, schema `idp`, **no schema change and no migration**), the `IPasswordHasher` adapter over ASP.NET Core Identity `PasswordHasher`, `OpenIddictClientDirectory` (implements `IClientDirectory` over `IOpenIddictApplicationManager`, including the role property of today's `ClientRoles`), the options classes and `ProvisioningHostedService` that maps the options to a `ProvisioningPlan`, and `DependencyInjection`.
9. **`ClippyJobs.IdentityProvider.Api`**: `TokenEndpoint` takes the services of step 7 only (no `DbContext`, no repository, no OpenIddict stores), maps `TokenGrant` to the principal, keeps the rate limit and the console helpers (`hash`, `generate-key`).
10. **Tests**, mirroring Core: `IdentityProvider.Domain.Tests` and `IdentityProvider.Application.Tests` (fakes for the ports), and the existing `IdentityProvider.Tests` stays as the integration suite (token endpoint, provisioning, discovery, timing). Existing assertions stay unchanged, they prove that nothing changed.

### Docs
11. arc42:
    - 2.4 *Core split* row: mention the two Common libraries and that the IdP uses the same layering,
    - 5.1 diagram and table: `ClippyJobs.Common.Abstractions`, `ClippyJobs.Common` (replaces the row `ClippyJobs.Hosting`) and the IdP projects, and the sentences "`Core.Domain` depends on nothing" and "The IdP projects do not depend on Core" (now: Domain and Application depend only on `Common.Abstractions`, which has no packages),
    - 5.2: every mention of the moved abstractions and exceptions (search `Core.Domain.Abstractions`, `Core.Domain.Exceptions` and the names above),
    - 5.4: rewrite the layering diagram and table, remove "A minimal start is Api + Infrastructure", and state that the principal is built in the Api project,
    - every mention of `ClippyJobs.Hosting` in arc42 (5.1, 8.x, ADR-012 and others, search for it), 8.7 if it names the namespace, the glossary if it lists the types,
    - 7: nothing changes, check the build and compose text for project names.
12. `docs/analysis`: the repository layout and baseline rows of the README (`ClippyJobs.Hosting`, `IdentityProvider.Infrastructure # + .Domain / .Application when needed`), the sentence in [task 06](06-identity-provider-auth.md) that describes Api + Infrastructure as the IdP structure, and the links to `ClippyJobs.Hosting/...` in [task 03](03-logging-error-handling.md) and [task 19](19-configurable-settings-and-rate-limits.md).

## Acceptance Criteria
- [x] `IdentityProvider.Domain`, `.Application`, `.Infrastructure` and `.Api` exist with the dependency direction of arc42 5.4, and neither Domain nor Application references EF Core or OpenIddict.
- [x] Users are accessed through `IUserRepository` and saved through `IUnitOfWork`. No class outside Infrastructure uses `IdpDbContext`.
- [x] `TokenEndpoint` depends on Application services only.
- [x] `ClippyJobs.Common.Abstractions` has no package references and is the only shared project that Domain and Application layers reference. Core and the IdP both use it, and the IdP does not reference any Core project.
- [x] Behaviour is unchanged: the existing IdP integration tests pass without changes to their expectations, the database schema is untouched and `docker compose up --build` still works with the same `.env`.
- [x] `ClippyJobs.Hosting` is renamed to `ClippyJobs.Common` with unchanged behaviour, and no reference to the old name remains in code, Dockerfiles, CI or docs.
- [x] arc42 (2.4, 5.1, 5.2, 5.4), the ADR list and `docs/analysis` match the code.

## Tests
- Domain (test-first): `User` creation, `ReplaceRoles` (add, remove, keep, duplicates), `ChangePasswordHash`, `VerifyPassword` with a fake hasher.
- Application: authentication success, wrong password, unknown login (the dummy hash is verified, so the work is the same), client roles, token grant for a user and a client, provisioning idempotence (create, update, run twice, removed entry kept).
- Integration (existing suite, unchanged): password and client credentials grants, `invalid_grant` for a wrong password, rate limit, provisioning at start-up, discovery and JWKS.
- Build: whole solution, all Dockerfiles, `.github/workflows/ci.yml` (project names), and the `Core` and renamed `Common` test projects after the namespace changes.
