# ClippyJobs

## Where things are
- Architecture: [`docs/arc42/`](docs/arc42/README.md) (arc42, English, Mermaid). Key decisions: [`docs/arc42/adr/`](docs/arc42/09-architecture-decisions.md).
- Implementation tasks, target repository layout and the Definition of Done: [`docs/analysis/`](docs/analysis/README.md).
- Code conventions (.NET and general): [arc42 2.4](docs/arc42/02-architecture-constraints.md#24-conventions). Allowed packages: [arc42 2.1](docs/arc42/02-architecture-constraints.md#21-technical-constraints). Read both before writing code.

## Git & pull requests
- **Never merge pull requests.** The user merges PRs themselves. Creating, updating and retargeting PRs is fine. Merging is not, whether via `gh pr merge`, the API, or by merging locally into `main`/`test` and pushing.
- Feature branches use the `feature/<name>` prefix. PRs currently target the `test` branch.

## Documentation
- Every fact is documented in exactly one place. Elsewhere, link to it instead of repeating it.
- After completing a task, update arc42 if the change affects the architecture (building blocks, runtime flows, deployment, cross-cutting concepts). Add a new ADR for any new key decision.
- When you change something, search the docs for every other place that mentions it and update those too.

## Frontend
- Use the `frontend-design` skill (installed in `.agents/skills/frontend-design`) whenever building or restyling Angular UI in `ClippyJobsApp/`: new pages, layouts, components and styling.
