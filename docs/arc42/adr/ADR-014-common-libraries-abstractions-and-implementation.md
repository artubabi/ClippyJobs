# ADR-014: Shared Libraries in the Abstractions + Implementation Style

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted. Since [ADR-020](ADR-020-demo-users-in-microsoft-identity.md) the IdP needs no repository of its own, and its Domain and Application layers no longer reference `Common.Abstractions`.

## Context
Core and the identity provider (IdP) need the same building blocks: aggregate and repository contracts, the unit of work, the clock, `FriendlyException`, and the hosting code (Serilog, correlation id, error handling, rate limiting). The IdP must not depend on Core ([ADR-005](ADR-005-openiddict-idp-jwt-roles.md)), yet it should follow the same layering ([ADR-001](ADR-001-modular-core-clean-architecture.md)). The Domain layers must keep depending on nothing but package-free code.

## Decision
Shared code lives in two libraries, organised like NuGet packages (as `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.Logging`):
- `ClippyJobs.Common.Abstractions`: contracts and base types, **no packages**. Referenced by every Domain and Application layer.
- `ClippyJobs.Common`: implementations for hosts, **with packages** (the former hosting library). Referenced by hosts and Infrastructure projects, never by Domain or Application.

The IdP gets its own `Domain`, `Application` and `Infrastructure` projects that use `Common.Abstractions` instead of Core ([5.4](../05-building-block-view.md#54-level-2--clippyjobsidentityprovider)). Project dependencies: [5.1](../05-building-block-view.md#51-level-1--system-containers).

Rejected:
- One single `Common` project: Domain would get Serilog and ASP.NET Core packages and break the rule that Domain depends on nothing.
- Feature packages per concern (`Common.Hosting`, `Common.Persistence`, ...): too many projects for the size of the system. The split can be made later because the namespaces stay.
- A shared EF repository base: it would need an EF Core package in the shared library, so the IdP has its own small `EfRepository<T>`.

## Consequences
- (+) Core and the IdP share contracts and exceptions without a dependency between them.
- (+) The IdP is testable per layer without a database, like Core.
- (−) Two more projects and two more test projects.
- (−) The IdP repeats the few lines of an EF repository base.
