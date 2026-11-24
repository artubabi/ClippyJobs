# ClippyJobs

## Repository layout
- `ClippyJobsApp/` – Angular app (routing, SCSS, no SSR)
- `ClippyJobsApi/` – ASP.NET Core 10 minimal API, solution `ClippyJobsApi.slnx`
- `docker-compose.yml` – runs both: API on host port 5000, app on host port 8080 (`/api/` on the app is proxied to the API)

## Git & pull requests
- **Never merge pull requests.** The user merges PRs themselves. Creating, updating and retargeting PRs is fine; merging (via `gh pr merge`, the API, or locally merging into `main`/`test` and pushing) is not.
- Commits must be authored as `artubabi <58470320+artubabi@users.noreply.github.com>` so GitHub attributes them to the `artubabi` account.
- Feature branches use the `feature/<name>` prefix. PRs currently target the `test` branch.

## Architecture documentation
- Architecture is documented in `docs/arc42/` (arc42, English, Mermaid diagrams); key decisions in `docs/arc42/adr/`.
- Implementation analysis and tasks live in `docs/analysis/`.
- After completing a task, update the arc42 docs if the change affects architecture (building blocks, runtime flows, deployment, cross-cutting concepts); add a new ADR for any new key decision.

## Code conventions (.NET)
- Use primary constructors.
- Use minimal APIs (no MVC controllers); every endpoint declares its authorization policy explicitly.
- Keep services small and focused on one use case — no "UberService" or "UberEntity".
- Follow SOLID, especially the dependency inversion principle: interfaces live in `ClippyJobs.Core.Domain`, implementations in `Core.Application` / `Core.Infrastructure`.
- Rich entities: state changes only through entity methods that enforce invariants.
- Data access only through the repository pattern (`IRepository<T>` + specific repositories).
