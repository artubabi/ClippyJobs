# 7. Deployment View

[← Back to contents](README.md)

## 7.1 Infrastructure – docker compose (local / demo environment)

```mermaid
flowchart TB
    subgraph host["Developer host (Docker)"]
        subgraph def["network: default (host ports, Internet access)"]
            app["app<br/>clippyjobs-app<br/>nginx + Angular<br/>:8443 → 443<br/>:5001 → api, :5002 → idp"]
            api["api<br/>clippyjobs-api<br/>no host port"]
            idp["idp<br/>clippyjobs-idp<br/>no host port"]
        end
        subgraph back["network: backend (internal, no Internet)"]
            agent["agent<br/>clippyjobs-agent<br/>no host port"]
            mcp["mcp<br/>clippyjobs-mcp<br/>no host port"]
            mssql[("mssql<br/>mcr.microsoft.com/mssql/server<br/>volume mssql-data<br/>schemas dbo + idp<br/>127.0.0.1:14330 → 1433")]
            migr["migrator<br/>clippyjobs-dbmigrator<br/>one-off job"]
        end
        subgraph eg["network: egress"]
            agent_e["agent"]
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
    agent --> mcp
    mcp --> api
    mcp --> idp
    agent_e --> internet
    api --> mssql
    idp --> mssql
    migr --> mssql
    api -.-> logs
    idp -.-> logs
    migr -.-> logs
    mcp -.-> logs
```

**Networks.** `backend` is `internal: true`: `mssql`, `migrator`, `api`, `idp`, `agent` and `mcp` talk to each other there, and it has no route to the host or the Internet. An internal network cannot publish a port, so `mssql` is also on `db-access`, which no other container uses. It carries only the port for database tools, and masquerading is off there, so `mssql` still has no Internet access. `api` and `idp` publish host ports and `app` must reach them, so they are also on `default`. `app` is on `default` only, so it cannot reach `agent`, `mcp` or `mssql`. `mcp` is on `backend` only, so neither the host nor the browser can reach it, and it has no Internet access. `agent` is on `backend` and on `egress`, the only network that carries its outbound traffic (Anthropic API). Known gap: `app`, `api` and `idp` still have outbound Internet access through `default` ([D8](11-risks-and-technical-debt.md#112-technical-debt-deliberate-simplifications)).

| Service | Image / project | Host port | Notes |
|---------|-----------------|-----------|-------|
| `certs` | `certificates/` (Alpine, `openssl`) | – | One-off job without a network, before every other service except `mssql` and `migrator`. Creates the [certificates](#certificates). |
| `app` | `ClippyJobsApp` (Angular build, nginx) | 8443, 5001, 5002 | The only entry from the host, except for the database. Its ports are published on `127.0.0.1` only, because the passwords of the demo users are public. On 8443 it serves the app and proxies `/api/` → `api` and `/idp/` → `idp` (prefixes stripped). 5001 and 5002 are the own addresses of `api` and `idp`. nginx serves them too, because it can redirect a plain HTTP request on an HTTPS port to `https://`, while Kestrel closes the connection without an answer. Sends the security headers of [8.4.6](08-crosscutting-concepts.md#846-browser-security-headers). Has the fixed address `172.29.250.10` in the compose network (subnet `172.29.250.0/24`), because `api` and `idp` trust only this address for `X-Forwarded-For`. |
| `api` | `ClippyJobs.Api` | 5001, through `app` | Starts after `migrator` completes (`depends_on: service_completed_successfully`). Anonymous `GET /health` includes a database check. Uses the database through the `clippyjobs_api` login ([8.2](08-crosscutting-concepts.md#82-persistence)). Also runs the run-timeout and the fairness audit background services ([5.6](05-building-block-view.md#56-level-2--fairness-audit-execution)), so an audit is started from the web app and a restart of `api` interrupts a running audit. Writes Serilog files to the `logs` volume (mounted at `/app/logs`). |
| `idp` | `ClippyJobs.IdentityProvider.Api` (`Dockerfile.idp`) | 5002, through `app` | Separate container. Starts after `migrator`. Uses the `idp` schema through the `clippyjobs_idp` login. Provisions the configured clients at start-up. Writes Serilog files to the `logs` volume. |
| `agent` | `clippyjobs-agent` (`ClippyJobsAgent/`, Python) | – | Listens on 8443 on the `backend` network only ([networks](#71-infrastructure--docker-compose-local--demo-environment)). Starts after `api`, `idp` and `mcp`. The only container with the Anthropic API key and the only one whose Internet access is intended. Starts even without `ANTHROPIC_API_KEY` or `AGENT_SERVICE_API_KEY`, then in degraded mode ([7.2](#72-configuration-and-secrets)). Its assistant mode connects to `mcp` on `https://mcp:8443/mcp` with `MCP_SERVICE_API_KEY` ([5.3](05-building-block-view.md#assistant-mode)). |
| `mcp` | `ClippyJobs.McpServer.Api` (`Dockerfile.mcp`, build context: the repository root, because the image bundles `README.md`, `docs/demo.md` and `docs/arc42`; `Dockerfile.mcp.dockerignore` limits the context) | – | Read-only MCP server on `https://mcp:8443/mcp` ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp)), on the `backend` network only; its client is the agent's assistant mode. Starts after `api` and `idp`. Health check: `dotnet ClippyJobs.McpServer.Api.dll healthcheck` (anonymous `GET /health`, no API call). Without `MCP_SERVICE_API_KEY`, or with a key or client secret shorter than 32 characters, the container stops at start-up and the rest of the system runs on, without the AI assistant. A change of the documentation needs a rebuild of the image. Writes Serilog files to the `logs` volume. |
| `mssql` | MS SQL Server 2022 (container, image pinned to a specific tag) | 14330, on `127.0.0.1` only | The host port is for database tools ([README](../../README.md#database-access)); the containers use `mssql:1433`. Data in the `mssql-data` volume, `sqlcmd` health check |
| `migrator` | `ClippyJobs.DbMigrator` (`Dockerfile.migrator`) | – | Starts after `mssql` is healthy. Runs the DbUp scripts (Core and `idp` schemas), then the seeder (when `SEED_SYNTHETIC_DATA=true`), and exits. Writes Serilog files to the `logs` volume. |

<a id="certificates"></a>**Certificates** ([ADR-022](adr/ADR-022-https-only-with-local-ca.md)). All web traffic is HTTPS, to the host and between the containers. The job `certs` creates a local certificate authority (CA) and a certificate per service when any of them is missing, does not fit or expires within 30 days, and otherwise changes nothing. The certificates are valid for the service name and `localhost` (`app`: `localhost` only) for 820 days. The key of the CA is deleted after signing. Each service has its own volume, mounted at `/certs`, with `tls.key` (readable only by the user of the service), `tls.crt` and `ca.crt`. Running services read new certificates after `docker compose restart`. The import into the browser: [README](../../README.md#trust-the-certificate).

Every caller checks that the certificate comes from the CA:

| Caller | Setting |
|--------|---------|
| nginx (`app`) → `api`, `idp` | `proxy_ssl_verify on` with `proxy_ssl_trusted_certificate`; nginx checks nothing by default |
| `api`, `mcp` → `idp`, `api`, `agent` | `SSL_CERT_FILE` |
| `agent` → `idp`, `api` | `CLIPPYJOBS_CA_FILE`, used by the HTTP client |
| Claude CLI in `agent` → `mcp` | `NODE_EXTRA_CA_CERTS`, set from `CLIPPYJOBS_CA_FILE` for the assistant only. `SSL_CERT_FILE` must not be set in this container: it would replace the public authorities, which the Anthropic API needs |

The connections to SQL Server are encrypted too, but do not check its certificate.

## 7.2 Configuration and Secrets

All secrets are passed as environment variables (an `.env` file outside version control; the repository contains only `.env.example`). When running locally without Docker, the .NET hosts use `dotnet user-secrets`. Default values of the limits are listed in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits). Every optional `.env` variable is listed with its default, commented out, in `.env.example`. An empty value falls back to the default (compose's `${VAR:-default}`), and a change needs `docker compose up -d <service>` (a plain `restart` keeps the old environment).

| Variable | Used by | Description |
|----------|---------|-------------|
| `MSSQL_BIND_ADDRESS`, `MSSQL_HOST_PORT` | compose | Host address and port on which SQL Server is published (defaults `127.0.0.1` and `14330`, not 1433, which a SQL Server on the host may use). Another address opens the database to that network: Docker publishes ports past host firewalls such as `ufw`, so restrict access in the network firewall and never use `0.0.0.0`. |
| `MSSQL_SA_PASSWORD` | mssql, migrator | Database administrator password (local environment only). Compose builds the `ConnectionStrings__ClippyJobs` of the migrator from it. |
| `API_DB_PASSWORD` | migrator, api | Password of the `clippyjobs_api` SQL login ([8.2](08-crosscutting-concepts.md#82-persistence)). The migrator creates the login once, as for `IDP_DB_PASSWORD`: a later change of either variable does not change the login, so the API or the IdP could no longer sign in. The API uses it in its `ConnectionStrings__ClippyJobs`. |
| `IDP_DB_PASSWORD` | migrator, idp | Password of the `clippyjobs_idp` SQL login, which is limited to the `idp` schema. The migrator creates the login. The IdP uses it in `ConnectionStrings__Idp`. |
| `ConnectionStrings__ClippyJobs` | api, migrator | Core database connection string |
| `ConnectionStrings__Idp` | idp | Connection string of the IdP login (limited to the `idp` schema) |
| `Idp__Clients__<n>__ClientId`, `Idp__Clients__<n>__ClientSecret`, `Idp__Clients__<n>__Roles__<m>` | idp | Clients provisioned at start-up, with their roles (e.g. the agent client with role `Agent`) |
| `Idp__SigningKeyPem`, `Idp__Issuer` | idp | RS256 private key (PEM, `\n` accepted for line breaks) and the issuer written into tokens and discovery (`https://idp:8443/` in compose, so the API can validate it) |
| `ForwardedHeaders__KnownProxies__<n>` | api, idp | Addresses of the proxies trusted for `X-Forwarded-For` (compose: the nginx container, `172.29.250.10`). Rate limiting uses the client address taken from it ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). |
| `ASPNETCORE_HTTPS_PORTS`, `ASPNETCORE_HTTP_PORTS`, `Kestrel__Certificates__Default__Path`, `Kestrel__Certificates__Default__KeyPath`, `SSL_CERT_FILE` | api, idp, mcp | HTTPS port 8443, no HTTP port (empty value), the certificate and key of the service, and the CA it trusts (not in `idp`, which calls nobody) ([certificates](#certificates)) |
| `Jwt__Authority`, `Jwt__Audience`, `Jwt__RequireHttpsMetadata` | api | IdP address (discovery/JWKS), expected audience and whether discovery needs HTTPS (default `true`; compose does not change it) |
| `API_IDP_CLIENT_SECRET`, `MCP_IDP_CLIENT_SECRET` | compose | Secrets (generated by `scripts/init-env.sh`/`.ps1` as 64 hexadecimal characters) of the IdP clients `clippyjobs-api` and `clippyjobs-mcp` that exchange tokens ([5.4](05-building-block-view.md#token-exchange)). Compose maps them to `Idp__Clients__1__ClientSecret` and `Idp__Clients__2__ClientSecret` for the IdP and to `TokenExchange__ClientSecret` of the `api` and the `mcp` service, and the exchange rules to `Idp__Clients__<n>__Exchange__<m>__*`. Optional: `MCP_TOKEN_LIFETIME_MINUTES` (10) and `MCP_API_TOKEN_LIFETIME_MINUTES` (2) set the lifetime of the exchanged tokens. |
| `TokenExchange__TokenEndpoint`, `TokenExchange__ClientId`, `TokenExchange__ClientSecret`, `TokenExchange__Audience`, `TokenExchange__Scope` | api, mcp | How the host exchanges tokens at the IdP ([5.4](05-building-block-view.md#token-exchange)). Compose sets only the secret; the code has the other values as defaults (`https://idp:8443/connect/token`; `api`: client `clippyjobs-api`, audience `clippyjobs-mcp`, scope `mcp:read`; `mcp`: client `clippyjobs-mcp`, audience `clippyjobs-api`, scope `api:read`). A secret that is missing or shorter than 32 characters stops the host at start-up. |
| `IDP_SIGNING_KEY_PEM`, `AGENT_CLIENT_ID`, `AGENT_CLIENT_SECRET` | compose | `.env` values that compose maps to `Idp__SigningKeyPem` and to `Idp__Clients__0__ClientId`, `Idp__Clients__0__ClientSecret` (role `Agent`). Roles of clients are set in `docker-compose.yml`, so adding one is a configuration change. `.env.example` shows how to generate the key by hand, `scripts/init-env.sh` (and `.ps1`) generates all of them and never overwrites a value that is set. The users are not configured: the migrator creates them ([8.2](08-crosscutting-concepts.md#82-persistence)). |
| `AgentService__BaseUrl`, `AgentService__ApiKey` | api | Agent service address (`https://agent:8443` in compose) and shared service key (compose maps `AGENT_SERVICE_API_KEY`). The API calls `POST {BaseUrl}/runs` and `POST {BaseUrl}/assistant` with the key and, for the dashboard and the screening panel, `GET {BaseUrl}/health` without it (status relay, [5.2.3](05-building-block-view.md#523-infrastructure)). |
| `Screening__DailyBudgetUsd`, `Screening__MaxApplicationsPerRun`, `Screening__MaxTurns`, `Screening__MaxBudgetUsd`, `Screening__RunTimeoutMinutes`, `Screening__TimeoutCheckIntervalSeconds` | api | Screening limits and the timeout check interval ([8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). `MaxTurns` and `MaxBudgetUsd` are the limits sent with each run, the agent's own `AGENT_MAX_*` values are the upper bound. Compose sets them from the optional `.env` values `SCREENING_DAILY_BUDGET_USD`, `SCREENING_MAX_APPLICATIONS_PER_RUN`, `SCREENING_MAX_TURNS`, `SCREENING_MAX_BUDGET_USD`, `SCREENING_RUN_TIMEOUT_MINUTES` and `SCREENING_TIMEOUT_CHECK_INTERVAL_SECONDS`. The defaults in `docker-compose.yml` repeat the table in 8.4.4, because the .NET configuration binder rejects an empty value for a number. |
| `Assistant__RequestTimeoutSeconds`, `Assistant__MaxMessages`, `Assistant__MaxMessageLength` | api | How long the API waits for the agent's answer to one assistant question and the largest conversation it accepts (the last two not exposed through `.env`); defaults, valid range and the time-out chain agent < API < nginx in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), endpoint in [5.2.12](05-building-block-view.md#5212-assistant-api). A value outside the range stops the API at start-up. Compose sets the wait from the optional `.env` value `ASSISTANT_API_TIMEOUT_SECONDS`. |
| `FairnessAudit__DefaultBudgetUsd`, `FairnessAudit__MaxBudgetUsd`, `FairnessAudit__MaxConcurrency`, `FairnessAudit__PollIntervalSeconds`, `FairnessAudit__RunWaitMinutes`, `FairnessAudit__MaxConsecutiveStartFailures` | api | The budget the start dialog proposes (default 5 USD) and the highest budget of one audit (100 USD), runs in flight (4), poll interval (2 s), wait for one run (20 min) and refused starts in a row before the audit fails (3) ([5.6](05-building-block-view.md#56-level-2--fairness-audit-execution), budget rule in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). Compose sets them from the optional `.env` values `FAIRNESS_AUDIT_BUDGET_USD`, `FAIRNESS_AUDIT_MAX_BUDGET_USD`, `FAIRNESS_AUDIT_MAX_CONCURRENCY`, `FAIRNESS_AUDIT_POLL_INTERVAL_SECONDS`, `FAIRNESS_AUDIT_RUN_WAIT_MINUTES` and `FAIRNESS_AUDIT_MAX_CONSECUTIVE_START_FAILURES`. |
| `RateLimiting__<Policy>__TokenLimit`, `RateLimiting__<Policy>__TokensPerPeriod`, `RateLimiting__<Policy>__ReplenishmentPeriodSeconds` | api, idp, mcp | Token bucket parameters per policy (`PublicSubmissions`, `AgentTools` and `Assistant` in the API, `SignIn`, `Token` and `TokenExchange` in the IdP, `McpTools` and `McpTotal` in the MCP server). Compose sets them from the optional `.env` values `RATE_LIMIT_<POLICY>_BURST`, `RATE_LIMIT_<POLICY>_REFILL` and `RATE_LIMIT_<POLICY>_PERIOD_SECONDS` (`<POLICY>` is `PUBLIC`, `SIGN_IN`, `TOKEN`, `TOKEN_EXCHANGE`, `AGENT_TOOLS`, `ASSISTANT`, `MCP` or `MCP_TOTAL`). The compose default of `PublicSubmissions` is relaxed for the demo, see the table in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits), which also states the valid values. |
| `Idp__Token__Audience`, `Idp__Token__UserTokenLifetimeMinutes`, `Idp__Token__ClientTokenLifetimeMinutes` | idp | Audience and lifetimes of the issued tokens. They are deliberately not exposed through `.env`, because token lifetimes and the audience are security settings tied to the JWT configuration of the API. |
| `Idp__Clients__<n>__Public`, `Idp__Clients__<n>__RedirectUris__<m>` | idp | A public client: no secret, but the addresses that may receive a code, compared as exact text ([5.4](05-building-block-view.md#sign-in-endpoints)). Compose configures `clippyjobs-app` for `https://localhost:8443` and for `ng serve` on `http://localhost:4200`. |
| `Idp__SignIn__PageUrl`, `Idp__SignIn__PublicPrefix` | idp | The login page (`/login`) and the path under which the browser reaches the IdP (`/idp` in compose, none by default) |
| `CvLimits__MaxSizeMb`, `CvLimits__MaxPages`, `CvLimits__ParseTimeoutSeconds` | migrator, api | PDF limits applied when CVs are registered (defaults 5, 10, 10). Compose sets them from the optional `.env` values `CV_MAX_SIZE_MB`, `CV_MAX_PAGES` and `CV_PARSE_TIMEOUT_SECONDS`. |
| `ANTHROPIC_API_KEY` | agent | Model API key. Optional for starting the system: when it is missing the agent starts **degraded**, `GET /health` returns `"model":"unconfigured"` and `POST /runs` and `POST /assistant` return `503` with `{"code":"agent.not_configured"}`. The service reads the key at start-up and removes it from its process environment. |
| `AGENT_CLIENT_ID`, `AGENT_CLIENT_SECRET` | agent | Client credentials for obtaining a token from the IdP (the same values the IdP provisions) |
| `CLIPPYJOBS_API_URL`, `IDP_URL` | agent | Addresses of the API (default `https://api:8443`) and the IdP (`https://idp:8443` in compose) |
| `CLIPPYJOBS_CA_FILE` | agent | CA file for the calls to the other services ([certificates](#certificates)). Unset: the public authorities apply |
| `AGENT_SERVICE_API_KEY` | agent | Key used by the API to authenticate run requests, at least 32 characters (a shorter value stops the agent at start-up). Unset has the same degraded behaviour as a missing model key: runs are refused (`503`), never accepted without a key. |
| `AGENT_MAX_TURNS`, `AGENT_MAX_BUDGET_USD`, `AGENT_RUN_TIMEOUT_SECONDS` | agent | Run limits and wall-clock limit of one run, upper bound for the limits of a run request ([5.3](05-building-block-view.md#agent-service-implementation)). Defaults in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits). An empty value counts as unset, so compose passes `${VAR:-}` and the default of the code applies. |
| `AGENT_MODEL` | agent | Model used for runs and assistant questions, default Claude Sonnet (`claude-sonnet-5-5`) |
| `ASSISTANT_MAX_TURNS`, `ASSISTANT_MAX_BUDGET_USD`, `ASSISTANT_TIMEOUT_SECONDS` | agent | Limits of one assistant question (defaults in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)), each capped by the matching `AGENT_*` limit of a run ([5.3](05-building-block-view.md#assistant-mode)). Empty counts as unset. |
| `CLIPPYJOBS_MCP_URL` | agent | Address of the MCP server for the assistant (`https://mcp:8443/mcp` in compose and by default) |
| `MCP_SERVICE_API_KEY` | mcp, agent | Key that MCP clients send in `X-Service-Key`, at least 32 characters. Compose maps it to `Mcp__ServiceApiKey` for the MCP server and passes it unchanged to the agent, whose assistant mode is the client. Missing or shorter: the MCP server stops at start-up, and the agent answers `POST /assistant` with `503 assistant.not_configured` (a shorter key stops the agent too). The agent removes it from its process environment after reading it. `scripts/init-env.sh` (and `.ps1`) generates it. |
| `Mcp__Authority`, `Mcp__Audience`, `Mcp__Scope`, `Mcp__RequireHttpsMetadata` | mcp | The IdP that signs the tokens the MCP server validates, and the audience and scope they must have (compose: `https://idp:8443`, audience `clippyjobs-mcp`, the default scope `mcp:read`, HTTPS metadata required, as in the API). `Authority` is required; the server stops at start-up without it ([8.3](08-crosscutting-concepts.md#83-authentication-and-authorisation)). |
| `Mcp__ApiBaseUrl`, `Mcp__MaxResultCharacters`, `Mcp__RequestTimeoutSeconds`, `Mcp__MaxApiResponseBytes` | mcp | API address (`https://api:8443/` in compose), the largest tool result in characters, the time limit of one MCP request and the largest API answer the server reads (not exposed through `.env`) ([5.7](05-building-block-view.md#57-level-2--clippyjobs-mcp), defaults in [8.4.4](08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). Compose sets the result size and the time limit from the optional `.env` values `MCP_MAX_RESULT_CHARACTERS` and `MCP_REQUEST_TIMEOUT_SECONDS`. |
| `SEED_SYNTHETIC_DATA` | migrator | Enables the synthetic data seeder (`false` when unset, `.env.example` sets `true`). Running the migrator again does not duplicate data. |

## 7.3 Start-up Order

1. `certs` (certificates, exits with code 0) and `mssql` (health check),
2. `migrator` (schemas, demo users, optionally synthetic data seed, exits with code 0),
3. `idp`, then `api`,
4. `mcp` (after `api` and `idp`), then `agent` (after `api`, `idp` and `mcp`), and `app`.

## 7.4 CI

A GitHub Actions pipeline runs on every pull request:
- .NET: `dotnet build` (analyzers as lint) and `dotnet test` (the integration tests start SQL Server in Testcontainers, so the runner needs Docker),
- Angular: `ng lint`, `prettier --check`, `tsc --noEmit`, `ng test`, `ng build`,
- secret scan: gitleaks over the pull request (known false positives are listed by fingerprint in `.gitleaksignore`),
- agent service: `ruff check`, `ruff format --check`, `mypy --strict`, `pytest`.

Tests never call the real model. The agent and the Anthropic client are replaced with fakes.
