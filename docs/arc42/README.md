# ClippyJobs – Architecture Documentation (arc42)

[← Back to repository README](../../README.md)

ClippyJobs is a recruitment support application in which an AI agent screens synthetic CVs and a recruiter makes every decision. The requirements and goals are in [section 1](01-introduction-and-goals.md).

This documentation follows the [arc42](https://arc42.org) template. Implementation tasks are kept separately in [`docs/analysis`](../analysis/README.md).

## Contents

| # | Section | Content |
|---|---------|---------|
| 1 | [Introduction and Goals](01-introduction-and-goals.md) | Requirements, quality goals, stakeholders |
| 2 | [Architecture Constraints](02-architecture-constraints.md) | Technical and organisational constraints, assumptions, conventions |
| 3 | [Context and Scope](03-context-and-scope.md) | Business and technical context, scope |
| 4 | [Solution Strategy](04-solution-strategy.md) | Key decisions and approaches |
| 5 | [Building Block View](05-building-block-view.md) | Containers, Core modules, IdP, agent and its tools, MCP server |
| 6 | [Runtime View](06-runtime-view.md) | Key scenarios |
| 7 | [Deployment View](07-deployment-view.md) | Docker containers, configuration |
| 8 | [Cross-cutting Concepts](08-crosscutting-concepts.md) | Domain model, persistence, auditing, security, threat model, logging, errors |
| 9 | [Architecture Decisions](09-architecture-decisions.md) | ADR index ([adr/](adr/)) |
| 10 | [Quality Requirements](10-quality-requirements.md) | Quality tree, quality scenarios |
| 11 | [Risks and Technical Debt](11-risks-and-technical-debt.md) | Risks, mitigations, known simplifications |
| 12 | [Glossary](12-glossary.md) | Domain and technical terms |

## Conventions

- Diagrams are text-based ([Mermaid](https://mermaid.js.org)) and render directly on GitHub.
- Each fact is described in one section only. Other sections link to it.
