# 7. Deployment View

## 7.1 Infrastructure – docker compose (local / demo environment)

```mermaid
flowchart TB
    subgraph host["Developer host (Docker)"]
        subgraph front["network: frontend"]
            app["app<br/>clippyjobs-app<br/>nginx + Angular<br/>:8080 → 80"]
        end
        subgraph back["network: backend (internal)"]
            api["api<br/>clippyjobs-api<br/>:5000 → 8080"]
            idp["idp<br/>clippyjobs-idp<br/>:5001 → 8080"]
            agent["agent<br/>clippyjobs-agent<br/>isolated, no host port"]
            sched["scheduling<br/>clippyjobs-scheduling"]
            mssql[("mssql<br/>mcr.microsoft.com/mssql/server<br/>volume mssql-data")]
            migr["migrator<br/>clippyjobs-dbmigrator<br/>one-off job"]
            audit["fairness-audit<br/>clippyjobs-fairness-audit<br/>on demand (profile)"]
        end
        logs[["volume logs<br/>Serilog files"]]
    end
    internet["Anthropic API"]

    app --> api
    app --> idp
    api --> idp
    api --> agent
    agent --> api
    agent --> idp
    agent --> internet
    api --> mssql
    sched --> mssql
    audit --> mssql
    audit --> agent
    migr --> mssql
    api -.-> logs
    idp -.-> logs
    sched -.-> logs
    audit -.-> logs
    migr -.-> logs
```

| Service | Image / project | Host port | Notes |
|---------|-----------------|-----------|-------|
| `app` | `ClippyJobsApp` (Angular build, nginx) | 8080 | Proxies `/api/` → `api` and `/idp/` → `idp` |
| `api` | `ClippyJobs.Api` | 5000 | Starts after `migrator` completes (`depends_on: service_completed_successfully`) |
| `idp` | `ClippyJobs.IdentityProvider` | 5001 | RS256 private key from a secret or environment variable |
| `agent` | `clippyjobs-agent` (Python) | – | Reachable only on the internal network. The only container with the Anthropic API key and the only one with outbound Internet access. |
| `scheduling` | `ClippyJobs.Scheduling` | – | Worker, starts after `migrator` |
| `mssql` | MS SQL Server (container) | 1433 (dev only) | Data in the `mssql-data` volume, health check |
| `migrator` | `ClippyJobs.DbMigrator` | – | Runs the schema scripts (DbUp), then the `ClippyJobs.SyntheticData` seeder (when `SEED_SYNTHETIC_DATA=true`), and exits |
| `fairness-audit` | `ClippyJobs.FairnessAudit` | – | `audit` profile: `docker compose run fairness-audit --posting <id> ...` |

## 7.2 Configuration and Secrets

All secrets are passed as environment variables (an `.env` file outside version control; the repository contains only `.env.example`). When running locally without Docker, the .NET hosts use `dotnet user-secrets`.

| Variable | Used by | Description |
|----------|---------|-------------|
| `MSSQL_SA_PASSWORD` | mssql, migrator | Database administrator password (local environment only) |
| `ConnectionStrings__ClippyJobs` | api, scheduling, fairness-audit, migrator | Database connection string |
| `Idp__RecruiterLogin`, `Idp__RecruiterPasswordHash` | idp | Recruiter login (GUID) and the PBKDF2 hash of the password (the password is a GUID and is not stored anywhere) |
| `Idp__AgentClientId`, `Idp__AgentClientSecretHash` | idp | Agent service credentials |
| `Idp__SigningKeyPem` | idp | RS256 private key |
| `Jwt__Authority`, `Jwt__Audience` | api | IdP address (JWKS) and expected audience |
| `AgentService__BaseUrl`, `AgentService__ApiKey` | api, fairness-audit | Agent service address and shared service key |
| `Screening__DailyBudgetUsd`, `Screening__MaxApplicationsPerRun` | api | Daily cost limit and maximum number of CVs per run (default 50) |
| `CvUpload__MaxSizeMb`, `CvUpload__MaxPages` | api | PDF limits (default 5 MB, 10 pages) |
| `PublicSubmissions__PermitPerHourPerIp` | api | Rate limit for anonymous applications per IP (default 5 per hour) |
| `ANTHROPIC_API_KEY` | agent | Model API key |
| `AGENT_CLIENT_ID`, `AGENT_CLIENT_SECRET` | agent | Credentials for obtaining a token from the IdP |
| `AGENT_SERVICE_API_KEY` | agent | Key used by the API to authenticate run requests |
| `AGENT_MAX_TURNS`, `AGENT_MAX_BUDGET_USD` | agent | Run limits |
| `AGENT_MODEL` | agent | Model used for runs, default Claude Sonnet (`claude-sonnet-5-5`) |
| `SEED_SYNTHETIC_DATA` | migrator | Enables the synthetic data seeder |

## 7.3 Start-up Order

1. `mssql` (health check),
2. `migrator` (schema, optionally synthetic data seed, exits with code 0),
3. `idp`, then `api`, `agent`, `scheduling`,
4. `app`.

## 7.4 CI

A GitHub Actions pipeline runs on every pull request:
- .NET: `dotnet build` (analyzers as lint) and `dotnet test`,
- Angular: `ng lint`, `tsc --noEmit`, `ng test`,
- agent service: `ruff`, `mypy`, `pytest`.

Tests never call the real model. The agent and the Anthropic client are replaced with fakes.
