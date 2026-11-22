# ClippyJobs

## Repository layout
- `ClippyJobsApp/` – Angular app (routing, SCSS, no SSR)
- `ClippyJobsApi/` – ASP.NET Core 10 minimal API, solution `ClippyJobsApi.slnx`
- `docker-compose.yml` – runs both: API on host port 5000, app on host port 8080 (`/api/` on the app is proxied to the API)

## Git & pull requests
- **Never merge pull requests.** The user merges PRs themselves. Creating, updating and retargeting PRs is fine; merging (via `gh pr merge`, the API, or locally merging into `main`/`test` and pushing) is not.
- Commits must be authored as `artubabi <58470320+artubabi@users.noreply.github.com>` so GitHub attributes them to the `artubabi` account.
- Feature branches use the `feature/<name>` prefix. PRs currently target the `test` branch.
