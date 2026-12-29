# ClippyJobs

[![CI](https://github.com/artubabi/ClippyJobs/actions/workflows/ci.yml/badge.svg)](https://github.com/artubabi/ClippyJobs/actions/workflows/ci.yml)

ClippyJobs is a demonstration recruiting system. Candidates apply to published job postings through an anonymous careers portal, using one of the synthetic demo CVs. Recruiters sign in to a panel where they manage postings, follow applications through a pipeline and ask an AI screening agent to assess CVs and propose a shortlist.

The agent only advises. It reads sanitised CV text through a small set of run-scoped tools and cannot reject or move anybody: a human recruiter makes every decision, and every change is audited. In the panel, an AI assistant answers the recruiter's questions about the system and its live data, read-only and with links to the pages and the documentation. A separate fairness audit measures whether protected attributes change the agent's scores. All data is fictional. Goals, context and design are in the [architecture documentation](docs/arc42/README.md) (start with [introduction and goals](docs/arc42/01-introduction-and-goals.md)).

## Screenshots

All people and CVs shown are fictional.

| Careers portal | Recruiter dashboard |
|---|---|
| ![List of open positions in the careers portal](docs/images/careers.png) | ![Recruiter dashboard with the applications that wait for screening](docs/images/dashboard.png) |

| Pipeline | Candidate with a flagged CV |
|---|---|
| ![Pipeline board with application cards, some with a hidden text warning](docs/images/pipeline.png) | ![Candidate details with the hidden text warning](docs/images/candidate.png) |

| Fairness audit started by the auditor |
|---|
| ![New fairness audit with the attributes to test, the budget and the estimated cost](docs/images/fairness-audit.png) |

## Prerequisites

| Needed for | Tool |
|------------|------|
| Running the system and the [demo](docs/demo.md) | Docker with Compose v2, `curl` (for the security demos) |
| `scripts/init-env.sh` | bash and openssl. `scripts/init-env.ps1` needs PowerShell 7 |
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

`scripts/init-env.sh` copies [`.env.example`](.env.example) to `.env` when it is missing and fills every empty secret: the SQL Server passwords, the RS256 key of the identity provider, the agent client id and secret, the secrets of the token-exchange clients (`API_IDP_CLIENT_SECRET`, `MCP_IDP_CLIENT_SECRET`), the agent service key and the MCP service key (`MCP_SERVICE_API_KEY`). Values that are already set are kept, so it is safe to run again. `RECRUITER_*` lines in a `.env` from an earlier version have no effect and can be deleted. Optional settings (agent, AI assistant, screening and rate limits, fairness audit, CV limits, MCP server limits) are listed with their defaults, commented out, in `.env.example`: remove the `# ` to change one and run `docker compose up -d <service>`. The meaning of every variable is in [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets).

To enable the agent, put your key into `.env` before starting, or afterwards run `docker compose up -d agent` (it recreates the container; a plain `restart` would keep the old environment):

```
ANTHROPIC_API_KEY=sk-ant-...
```

The first start builds all images, migrates the database and seeds the demo data (`SEED_SYNTHETIC_DATA=true`, contents: [arc42 8.10](docs/arc42/08-crosscutting-concepts.md#810-synthetic-data)).

### Trust the certificate

Everything is served over HTTPS with certificates that the first start creates ([arc42 7.1](docs/arc42/07-deployment-view.md#certificates)). Until your computer trusts their authority, the browser shows a warning. Copy the authority out of the container and import it once, on the computer where the browser runs:

```bash
docker compose cp app:/certs/ca.crt ca.crt
```

| System | Import |
|---|---|
| Windows (PowerShell) | `Import-Certificate -FilePath ca.crt -CertStoreLocation Cert:\CurrentUser\Root` and confirm the question |
| macOS | `security add-trusted-cert -r trustRoot -k ~/Library/Keychains/login.keychain-db ca.crt` |
| Linux (Debian, Ubuntu) | For Chrome (package `libnss3-tools`, Chrome started at least once): `certutil -d sql:$HOME/.pki/nssdb -A -t C,, -n ClippyJobs -i ca.crt` |
| Firefox on any system | Settings, "View Certificates", "Authorities", "Import", and tick "identify websites" |

Restart the browser afterwards. The import trusts only ClippyJobs: the key of the authority no longer exists, so nobody can sign another certificate with it.

- `docker compose down -v` deletes the certificates, and `docker compose up` renews them after about two years. After a renewal run `docker compose restart`, because running services keep the old certificates. `docker compose logs certs` says whether they were created or kept.
- New certificates need a new import. Delete the old "ClippyJobs local CA" first, in the same place; on Linux with `certutil -d sql:$HOME/.pki/nssdb -D -n ClippyJobs`. This also undoes the import.
- If Docker runs in a virtual machine and the browser outside it, copy `ca.crt` to that computer and forward the ports 8443, 5001 and 5002 to its `localhost`, for example `vagrant ssh -- -L 8443:127.0.0.1:8443 -L 5001:127.0.0.1:5001 -L 5002:127.0.0.1:5002`. The certificates are valid only for `localhost`.

### What needs an Anthropic API key

Everything except the agent works without a key: careers portal, sign-in, postings, pipeline, rejection with audit history. Without `ANTHROPIC_API_KEY` the `agent` container starts in degraded mode and refuses runs. The recruiter dashboard and the screening panel then show the agent as "not configured" and the panel disables Start (if a start still reaches the API, it answers `screening.agent_unavailable`, HTTP 502), a fairness audit is refused at the start (`fairness_audit.agent_unavailable`, HTTP 502), and the AI assistant answers that it is not available (`assistant.agent_unavailable`, HTTP 502). Details: [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets) and [5.2.8](docs/arc42/05-building-block-view.md#528-screening-api). Runs with a key cost real money, within the limits of [arc42 8.4.4](docs/arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits).

## URLs

| What | URL |
|------|-----|
| Careers portal | <https://localhost:8443/careers> |
| Recruiter panel | <https://localhost:8443/recruiter> ([sign in](#sign-in)) |
| Auditor area | <https://localhost:8443/auditor> ([sign in](#sign-in)) |
| API health | <https://localhost:8443/api/health> (directly: <https://localhost:5001/health>) |
| Identity provider discovery | <https://localhost:8443/idp/.well-known/openid-configuration> (directly: <https://localhost:5002/.well-known/openid-configuration>) |

Ports and the role of each container: [arc42 7.1](docs/arc42/07-deployment-view.md#71-infrastructure--docker-compose-local--demo-environment).

## Sign in

Recruiters and auditors sign in at <https://localhost:8443/login>, and the role decides which area opens. The database migrator creates these demo users:

| Login | Password | Role | Can do |
|---|---|---|---|
| `recruiter` | `recruiter` | `Recruiter` | Everything in the recruiter panel |
| `auditor` | `auditor` | `Auditor` | Start, follow, cancel and read fairness audits, nothing else |

The password is the same as the login because this is a demonstration version ([ADR-020](docs/arc42/adr/ADR-020-demo-users-in-microsoft-identity.md)). Never put real data into it.

## Database access

SQL Server is published on this machine only, for tools such as SQL Server Management Studio (SSMS):

| Field | Value |
|---|---|
| Server name | `127.0.0.1,14330` (with a comma; the port is configurable, see [arc42 7.2](docs/arc42/07-deployment-view.md#72-configuration-and-secrets)) |
| Authentication | SQL Server Authentication, login `sa`, password `MSSQL_SA_PASSWORD` from `.env` |
| Trust server certificate | On |
| Database | `ClippyJobs` |

If Docker runs in a virtual machine and the tool outside it, open an SSH tunnel first, for example `vagrant ssh -- -L 14330:127.0.0.1:14330`, and keep it running.

## MCP server

The `mcp` container (`clippyjobs-mcp`) offers the live data of the recruiter panel and this documentation as read-only tools to AI clients over the Model Context Protocol, at `https://mcp:8443/mcp` inside the compose network only (no host port). A client (the [AI assistant](#ai-assistant) is the first) sends `X-Service-Key: <MCP_SERVICE_API_KEY>` and a token of the recruiter for the MCP server as `Authorization: Bearer` (only the API can get one, by [token exchange](docs/arc42/05-building-block-view.md#token-exchange); the token of the panel is refused), and sees exactly what the recruiter sees; no tool changes anything. Without `MCP_SERVICE_API_KEY` (at least 32 characters) only this container stops and the assistant is unavailable, so run `scripts/init-env.sh` again on an older `.env`. The documentation is copied into the image, so rebuild it (`docker compose up -d --build mcp`) after a documentation change. Tools, authentication and limits: [arc42 5.7](docs/arc42/05-building-block-view.md#57-level-2--clippyjobs-mcp).

## AI assistant

The "Assistant" button in the header of the recruiter panel opens a side panel where you ask questions such as "How many applications wait for screening?" or "Why is Start disabled?" in English or Polish. The assistant reads only through the MCP server on your behalf, with a short-lived token that can only read, so it sees exactly what you see, and it cannot change anything: it refuses to decide whom to reject or hire, to rank by protected attributes, to show CV text or secrets, and anything outside ClippyJobs. Answers link the pages of the panel and cite the documentation. The conversation is kept only in the browser tab and is gone after signing out. It needs `ANTHROPIC_API_KEY`, `AGENT_SERVICE_API_KEY` and `MCP_SERVICE_API_KEY` (all three filled by `scripts/init-env.sh` except the model key), and every question costs real money within its limits and a rate limit per recruiter ([arc42 8.4.4](docs/arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). Design: [ADR-018](docs/arc42/adr/ADR-018-ai-assistant-read-only-advisor.md), [arc42 5.3](docs/arc42/05-building-block-view.md#assistant-mode), [5.5](docs/arc42/05-building-block-view.md#assistant-ui) and [8.4.8](docs/arc42/08-crosscutting-concepts.md#848-ai-assistant).

## Demo

[`docs/demo.md`](docs/demo.md) walks through the main scenarios in a few minutes.

## Fairness audit

Sign in as the auditor ([demo users](#sign-in)), choose "New audit" and a job posting. The dialog shows the planned assessments and the estimated cost, and the audit starts only after you have set its budget and confirmed the cost. It needs the agent with a key and costs real money (budget rule, defaults and the size of the presets: [arc42 8.4.4](docs/arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). The report page shows the progress, offers Cancel and shows the result when the audit has ended. The preset "Quick" is for trying the feature: it has too few pairs for a verdict ([arc42 8.8](docs/arc42/08-crosscutting-concepts.md#88-fairness-audit-concept)). The recruiter does not see audits ([ADR-021](docs/arc42/adr/ADR-021-separate-auditor-role.md)). How the dialog and the audit work: [arc42 5.5](docs/arc42/05-building-block-view.md#55-level-2--clippyjobsapp) and [5.6](docs/arc42/05-building-block-view.md#56-level-2--fairness-audit-execution).

## Running the tests

| Part | Command |
|------|---------|
| .NET (integration tests start SQL Server with Testcontainers, so Docker must run) | `dotnet test ClippyJobsApi/ClippyJobsApi.slnx` |
| Angular (`ClippyJobsApp/`) | `npm ci`, then `npm run lint`, `npm run format:check`, `npm run typecheck`, `npm run test:ci`, `npm run build` |
| Agent (`ClippyJobsAgent/`) | `uv sync --frozen`, then `uv run ruff check .`, `uv run ruff format --check .`, `uv run mypy --strict .`, `uv run pytest` |

The tests never call the real model; what only a real model can show is a manual check ([arc42 8.5.3](docs/arc42/08-crosscutting-concepts.md#853-verification)). The same checks run in CI ([arc42 7.4](docs/arc42/07-deployment-view.md#74-ci)). To work on the Angular app against a running stack, see [`ClippyJobsApp/README.md`](ClippyJobsApp/README.md).

## Documentation

- Architecture (arc42, decisions in `adr/`): [`docs/arc42`](docs/arc42/README.md)
- Implementation tasks, target layout and Definition of Done: [`docs/analysis`](docs/analysis/README.md)
- Demo walkthrough: [`docs/demo.md`](docs/demo.md)
- Conventions for contributors and agents: [`CLAUDE.md`](CLAUDE.md)

## Licence

[MIT](LICENSE). Third-party parts keep their own licences: [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). To report a security problem, see [`SECURITY.md`](SECURITY.md).
