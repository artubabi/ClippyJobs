# ADR-001: Modular Core with Domain / Application / Infrastructure Layers

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
The system has substantial domain logic (pipeline, rejection rules, assessment validation) that must be developed test-first and protected from infrastructure concerns. Some functionality (IdP, migrations, synthetic data, fairness audit, agent) has a different lifecycle and is run differently from the API.

## Decision
- Core is split into `ClippyJobs.Core.Domain`, `ClippyJobs.Core.Application` and `ClippyJobs.Core.Infrastructure`. Dependencies point towards Domain (dependency inversion), and Domain depends on no framework.
- Hosts reference only `Core.Infrastructure`, which brings `Application` and `Domain` transitively.
- Shared contracts and exceptions live in the package-free `ClippyJobs.Common.Abstractions` ([ADR-014](ADR-014-common-libraries-abstractions-and-implementation.md)).
- Non-core functionality lives in separate projects (IdP, DbMigrator, SyntheticData, agent; the fairness audit was one until [ADR-016](ADR-016-fairness-audit-runs-in-the-api.md)). Hosts are thin and call `Core.Application`.
- Building blocks and project dependencies: [5.1](../05-building-block-view.md#51-level-1--system-containers).

## Consequences
- (+) Domain logic is testable without a database or HTTP. Infrastructure is easy to replace.
- (+) Non-core modules can evolve and be deployed independently.
- (−) More projects and more mapping (entities ↔ DTOs).
- (−) Rich entities require careful EF configuration (backing fields, private constructors).
