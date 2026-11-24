# 2. Architecture Constraints

## 2.1 Technical Constraints

| Constraint | Description |
|------------|-------------|
| .NET 10 backend | API built with ASP.NET Core **minimal APIs**. Solution in `.slnx` format. |
| Angular frontend | Angular SPA (routing, SCSS, no SSR) served by nginx, which proxies `/api/` to the API and `/idp/` to the IdP. |
| MS SQL database | MS SQL Server running in a container. |
| ORM: Entity Framework Core | Domain entities are mapped to tables with EF Core (Fluent API configuration in Infrastructure). |
| Migrations: DbUp | The database schema is created exclusively from SQL scripts executed by DbUp in a separate console application. **EF Core Migrations are not used.** |
| PDF CVs | CVs are accepted as PDF files (size and page limits). Text is extracted on the server. |
| Agent: Claude Agent SDK | The agent is built on the Claude Agent SDK (Python) with custom tools, not a single model call. Model: Claude Sonnet. |
| Logging: Serilog | Logs go to the console and to a daily rolling file with 30-day retention. |
| Authentication | Custom, simplified IdP. A single recruiter account (login and password are GUIDs stored in secrets), JWT tokens. Candidates use the careers portal without signing in. |
| Containerisation | The whole system runs with `docker compose`. |

## 2.2 Organisational Constraints

| Constraint | Description |
|------------|-------------|
| Synthetic data | Only synthetic or public data. No real personal or customer data. |
| No secrets in the repository | Sensitive configuration (passwords, keys, model API key) only through environment variables or user secrets. |
| Pull-request workflow | `feature/<name>` branches, pull requests into `test`, code review visible in the PR. |
| CI | Every pull request runs lint, type checking and tests (.NET, Angular, Python). |
| Test-first | Domain logic is developed test-first. |
| Documentation | arc42 (this documentation), short ADRs, threat model, README with from-scratch setup instructions. |

## 2.3 Assumptions

| Assumption | Description |
|------------|-------------|
| Isolated agent environment | The agent runs in an isolated environment: a separate container on the internal network, outbound traffic only to the Anthropic API, no network, file-system or shell tools. Under this assumption the agent processes the **full** sanitised CV, including personal data. All data is synthetic. |
| Anonymous candidates | Candidates have no accounts. The system does not verify a candidate's identity or e-mail address. |

## 2.4 Conventions

| Convention | Description |
|------------|-------------|
| Core split | `ClippyJobs.Core.Domain`, `ClippyJobs.Core.Application`, `ClippyJobs.Core.Infrastructure` (details in [section 5](05-building-block-view.md)). |
| Non-core functionality | Separate projects: IdP, database migrator, fairness audit, scheduling, synthetic data, agent service. |
| Rich entities | Entities contain behaviour and protect their invariants. No public setters that bypass the rules. |
| Dependency inversion | Interfaces (repositories, ports) live in Domain, implementations in Application or Infrastructure. |
| Repository pattern | Data access only through repository interfaces. |
| Small services, SOLID | No "UberService" or "UberEntity". One service covers one use case or a cohesive group of use cases. |
| C# style | Primary constructors, nullable reference types enabled. |
| Language | Code, technical names and documentation are in English. |
