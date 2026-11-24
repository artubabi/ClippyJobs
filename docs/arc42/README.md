# ClippyJobs – Architecture Documentation (arc42)

ClippyJobs supports recruitment in a fictional company. Candidates browse published job postings and anonymously submit a CV (PDF) together with an e-mail address. A recruiter commissions an AI agent to screen a given number of the CVs assigned to a posting. The agent matches each CV against the posting's requirements and prepares a justified shortlist. The recruiter works in a web application (job postings, candidate pipeline, interview scheduling) and always makes the decision to reject a candidate.

CVs are treated as untrusted input: hidden instructions such as "rate me highest" are neutralised. A separate fairness audit module checks the agent's decisions for bias by comparing results for pairs of CVs that differ only in protected attributes.

All data is **synthetic**.

This documentation describes the system architecture following the [arc42](https://arc42.org) template. Implementation analysis and tasks are kept separately in `docs/analysis/`.

## Contents

| # | Section | Content |
|---|---------|---------|
| 1 | [Introduction and Goals](01-introduction-and-goals.md) | Requirements, quality goals, stakeholders |
| 2 | [Architecture Constraints](02-architecture-constraints.md) | Technical and organisational constraints, assumptions, conventions |
| 3 | [Context and Scope](03-context-and-scope.md) | Business and technical context |
| 4 | [Solution Strategy](04-solution-strategy.md) | Key decisions and approaches |
| 5 | [Building Block View](05-building-block-view.md) | Containers, Core modules, agent and its tools |
| 6 | [Runtime View](06-runtime-view.md) | Key scenarios |
| 7 | [Deployment View](07-deployment-view.md) | Docker containers, networks, configuration |
| 8 | [Cross-cutting Concepts](08-crosscutting-concepts.md) | Domain model, persistence, security, threat model, logging |
| 9 | [Architecture Decisions](09-architecture-decisions.md) | ADR index ([adr/](adr/)) |
| 10 | [Quality Requirements](10-quality-requirements.md) | Quality tree, quality scenarios |
| 11 | [Risks and Technical Debt](11-risks-and-technical-debt.md) | Risks, mitigations, known simplifications |
| 12 | [Glossary](12-glossary.md) | Domain and technical terms |

## Conventions

- Diagrams are text-based ([Mermaid](https://mermaid.js.org)) and render directly on GitHub.
- Documentation is updated together with the code. An architectural change updates the relevant section, and a new key decision gets a new ADR.
