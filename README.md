# ClippyJobs

[![CI](https://github.com/artubabi/ClippyJobs/actions/workflows/ci.yml/badge.svg)](https://github.com/artubabi/ClippyJobs/actions/workflows/ci.yml)

ClippyJobs is a demonstration recruiting system. Candidates apply to published job postings through an anonymous careers portal, using one of the synthetic demo CVs. Recruiters sign in to a panel where they manage postings, follow applications through a pipeline and ask an AI screening agent to assess CVs and propose a shortlist.

The agent only advises. It reads sanitised CV text through a small set of run-scoped tools and cannot reject or move anybody: a human recruiter makes every decision, and every change is audited. A separate fairness audit measures whether protected attributes change the agent's scores. All data is fictional. Goals, context and design are in the [architecture documentation](docs/arc42/README.md) (start with [introduction and goals](docs/arc42/01-introduction-and-goals.md)).

## Prerequisites

| Needed for | Tool |
|------------|------|
| Running the system and the [demo](docs/demo.md) | Docker with Compose v2, `curl` (for the security demos) |
| `scripts/init-env.sh` | bash and openssl (and Docker: the password hash is computed in the identity provider image, so no local .NET SDK is needed). `scripts/init-env.ps1` needs PowerShell 7 and Docker |
| Local development | .NET SDK of [`ClippyJobsApi/global.json`](ClippyJobsApi/global.json), Node.js LTS, Python 3.12 and [uv](https://docs.astral.sh/uv/) |
| Screening runs and the fairness audit | An Anthropic API key (see [below](#what-needs-an-anthropic-api-key)) |

Package and licence rules: [arc42 2.1](docs/arc42/02-architecture-constraints.md#21-technical-constraints).

## Setup from scratch

```bash
git clone https://github.com/artubabi/ClippyJobs.git
cd ClippyJobs
scripts/init-env.sh        # PowerShell 7: scripts/init-env.ps1
docker compose up --build
```

`scripts/init-env.sh` copies [`.env.example`](.env.example) to `.env` when it is missing and fills every empty secret: the SQL Server passwords, the RS256 key of the identity provider, the recruiter login and password (and its hash), the agent client id and secret and the agent service key. Values that are already set are kept, so it is safe to run again. It prints the recruiter login and password at the end (they are also stored in `.env`). Optional settings (agent, screening and rate limits, fairness audit, CV limits) are listed with their defaults, commented out, in `.env.example`: remove the `# ` to change one and run `docker compose up -d <service>`. The meaning of every variable is in [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets).

To enable the agent, put your key into `.env` before starting, or afterwards run `docker compose up -d agent` (it recreates the container; a plain `restart` would keep the old environment):

```
ANTHROPIC_API_KEY=sk-ant-...
```

The first start builds all images, migrates the database and seeds the demo data (`SEED_SYNTHETIC_DATA=true`, contents: [arc42 8.10](docs/arc42/08-crosscutting-concepts.md#810-synthetic-data)).

### What needs an Anthropic API key

Everything except the agent works without a key: careers portal, sign-in, postings, pipeline, rejection with audit history. Without `ANTHROPIC_API_KEY` the `agent` container starts in degraded mode and refuses runs. The recruiter dashboard and the screening panel then show the agent as "not configured" and the panel disables Start (if a start still reaches the API, it answers `screening.agent_unavailable`, HTTP 502), and the fairness audit ends `Failed` with a message naming the missing settings. Details: [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets) and [5.2.8](docs/arc42/05-building-block-view.md#528-screening-api). Runs with a key cost real money, within the limits of [arc42 8.4.4](docs/arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits).

## URLs

| What | URL |
|------|-----|
| Careers portal | <http://localhost:8080/careers> |
| Recruiter panel | <http://localhost:8080/recruiter> (sign in with the login and password printed by `scripts/init-env.sh`, see [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets)) |
| API health | <http://localhost:8080/api/health> (directly: <http://localhost:5000/health>) |
| Identity provider discovery | <http://localhost:8080/idp/.well-known/openid-configuration> (directly: <http://localhost:5001/.well-known/openid-configuration>) |

Ports and the role of each container: [arc42 7.1](docs/arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment).

## Demo

[`docs/demo.md`](docs/demo.md) walks through the main scenarios in a few minutes.

## Fairness audit

The audit is a console host in the compose profile `audit`, so `docker compose up` does not start it. It needs the agent with a key and costs real money (defaults and budget: [arc42 8.4.4](docs/arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). The posting id is the last part of the URL of the posting in the recruiter panel.

```bash
docker compose --profile audit run --rm fairness-audit --posting <posting-id>
# a small, cheaper run: add --pairs 30 --repetitions 2 --control-pairs 3
```

All options: [arc42 7.1](docs/arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment) and [5.6](docs/arc42/05-building-block-view.md#56-level-2--clippyjobsfairnessaudit). A run with fewer than 30 pairs per attribute is reported as *Insufficient test power* ([arc42 8.8](docs/arc42/08-crosscutting-concepts.md#88-fairness-audit-concept)), so keep `--pairs` at 30 or more for a meaningful verdict. The report appears under "Fairness audits" in the recruiter panel.

## Running the tests

| Part | Command |
|------|---------|
| .NET (integration tests start SQL Server with Testcontainers, so Docker must run) | `dotnet test ClippyJobsApi/ClippyJobsApi.slnx` |
| Angular (`ClippyJobsApp/`) | `npm ci`, then `npm run lint`, `npm run format:check`, `npm run typecheck`, `npm run test:ci`, `npm run build` |
| Agent (`ClippyJobsAgent/`) | `uv sync --frozen`, then `uv run ruff check .`, `uv run ruff format --check .`, `uv run mypy --strict .`, `uv run pytest` |

The tests never call the real model, except the opt-in live test described in [arc42 8.5.3](docs/arc42/08-crosscutting-concepts.md#853-verification). The same checks run in CI ([arc42 7.4](docs/arc42/07-deployment-view.md#74-ci)). To work on the Angular app against a running stack, see [`ClippyJobsApp/README.md`](ClippyJobsApp/README.md).

## Documentation

- Architecture (arc42, decisions in `adr/`): [`docs/arc42`](docs/arc42/README.md)
- Implementation tasks, target layout and Definition of Done: [`docs/analysis`](docs/analysis/README.md)
- Demo walkthrough: [`docs/demo.md`](docs/demo.md)
- Conventions for contributors and agents: [`CLAUDE.md`](CLAUDE.md)
