# ADR-001: Modular Core with Domain / Application / Infrastructure Layers

**Status:** Accepted

## Context
The system has substantial domain logic (pipeline, rejection rules, interview conflicts, assessment validation) that must be developed test-first and protected from infrastructure concerns. Some functionality (IdP, migrations, synthetic data, fairness audit, periodic jobs, agent) has a different lifecycle and is run differently from the API.

## Decision
- Core is split into `ClippyJobs.Core.Domain` (rich entities, value objects, repository and port interfaces), `ClippyJobs.Core.Application` (small use-case services) and `ClippyJobs.Core.Infrastructure` (EF Core, repositories, HTTP clients, PDF extraction).
- Dependencies point towards Domain (dependency inversion). Domain depends on no framework.
- Non-core functionality lives in separate projects: `ClippyJobs.IdentityProvider`, `ClippyJobs.DbMigrator`, `ClippyJobs.SyntheticData` (library), `ClippyJobs.FairnessAudit`, `ClippyJobs.Scheduling`, `clippyjobs-agent`. The hosts (`Api`, `Scheduling`, `FairnessAudit`) are thin and call `Core.Application`.

## Consequences
- (+) Domain logic is testable without a database or HTTP. Infrastructure is easy to replace.
- (+) Non-core modules can evolve and be deployed independently.
- (−) More projects and more mapping (entities ↔ DTOs).
- (−) Rich entities require careful EF configuration (backing fields, private constructors).
