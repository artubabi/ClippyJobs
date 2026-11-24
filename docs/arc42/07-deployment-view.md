# 7. Widok wdrożenia

## 7.1 Infrastruktura – docker compose (środowisko lokalne / demonstracyjne)

```mermaid
flowchart TB
    subgraph host["Host deweloperski (Docker)"]
        subgraph front["sieć: frontend"]
            app["app<br/>clippyjobs-app<br/>nginx + Angular<br/>:8080 → 80"]
        end
        subgraph back["sieć: backend (wewnętrzna)"]
            api["api<br/>clippyjobs-api<br/>:5000 → 8080"]
            idp["idp<br/>clippyjobs-idp<br/>:5001 → 8080"]
            agent["agent<br/>clippyjobs-agent<br/>środowisko izolowane, brak portu na hoście"]
            sched["scheduling<br/>clippyjobs-scheduling"]
            mssql[("mssql<br/>mcr.microsoft.com/mssql/server<br/>wolumen mssql-data")]
            migr["migrator<br/>clippyjobs-dbmigrator<br/>job jednorazowy"]
            audit["fairness-audit<br/>clippyjobs-fairness-audit<br/>uruchamiany na żądanie (profil)"]
        end
        logs[["wolumen logs<br/>pliki Serilog"]]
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

| Usługa | Obraz / projekt | Port na hoście | Uwagi |
|--------|-----------------|----------------|-------|
| `app` | `ClippyJobsApp` (build Angular, nginx) | 8080 | Proxy `/api/` → `api`, `/idp/` → `idp` |
| `api` | `ClippyJobs.Api` | 5000 | Startuje po zakończeniu `migrator` (`depends_on: service_completed_successfully`) |
| `idp` | `ClippyJobs.IdentityProvider` | 5001 | Klucz prywatny RS256 z sekretu lub zmiennej środowiskowej |
| `agent` | `clippyjobs-agent` (Python) | – | Dostępny tylko w sieci wewnętrznej. Jedyny kontener z kluczem Anthropic API. |
| `scheduling` | `ClippyJobs.Scheduling` | – | Worker, startuje po `migrator` |
| `mssql` | MS SQL Server (kontener) | 1433 (tylko dev) | Dane w wolumenie `mssql-data`, healthcheck |
| `migrator` | `ClippyJobs.DbMigrator` | – | Uruchamia skrypty schematu (DbUp), a następnie seeder z `ClippyJobs.SyntheticData` (gdy `SEED_SYNTHETIC_DATA=true`) i kończy działanie |
| `fairness-audit` | `ClippyJobs.FairnessAudit` | – | Profil `audit`: `docker compose run fairness-audit --job <id> ...` |

## 7.2 Konfiguracja i sekrety

Wszystkie sekrety są przekazywane przez zmienne środowiskowe (plik `.env` poza repozytorium, w repo jest tylko `.env.example`). Przy uruchomieniu lokalnym bez Dockera hosty .NET korzystają z `dotnet user-secrets`.

| Zmienna | Używana przez | Opis |
|---------|---------------|------|
| `MSSQL_SA_PASSWORD` | mssql, migrator | Hasło administratora bazy (tylko środowisko lokalne) |
| `ConnectionStrings__ClippyJobs` | api, scheduling, fairness-audit, migrator | Connection string do bazy |
| `Idp__UserLogin`, `Idp__UserPasswordHash` | idp | Login rekrutera (GUID) i hash PBKDF2 jego hasła (hasło jest GUID-em, sama wartość hasła nie jest nigdzie zapisana) |
| `Idp__AgentClientId`, `Idp__AgentClientSecretHash` | idp | Poświadczenia serwisowe agenta |
| `Idp__SigningKeyPem` | idp | Klucz prywatny RS256 |
| `Jwt__Authority`, `Jwt__Audience` | api | Adres IdP (JWKS) i oczekiwana audiencja |
| `AgentService__BaseUrl`, `AgentService__ApiKey` | api, fairness-audit | Adres serwisu agenta i wspólny klucz serwisowy |
| `ANTHROPIC_API_KEY` | agent | Klucz API modelu |
| `AGENT_CLIENT_ID`, `AGENT_CLIENT_SECRET` | agent | Poświadczenia do pobrania tokenu z IdP |
| `AGENT_SERVICE_API_KEY` | agent | Klucz, którym API uwierzytelnia zlecenia |
| `AGENT_MAX_TURNS`, `AGENT_MAX_BUDGET_USD` | agent | Limity przebiegu |
| `AGENT_MODEL` | agent | Model przebiegu, domyślnie Claude Sonnet (`claude-sonnet-5-5`) |
| `Screening__DailyBudgetUsd` | api | Dzienny limit kosztów przebiegów |
| `SEED_SYNTHETIC_DATA` | migrator | Włącza seeder danych syntetycznych (`ClippyJobs.SyntheticData`) |
| `CvUpload__MaxSizeMb`, `CvUpload__MaxPages` | api | Limity pliku PDF (domyślnie 5 MB, 10 stron) |
| `PublicSubmissions__PermitPerHourPerIp` | api | Rate limit zgłoszeń anonimowych per IP (domyślnie 5 na godzinę) |

## 7.3 Kolejność uruchamiania

1. `mssql` (healthcheck),
2. `migrator` (schemat, opcjonalnie seed danych syntetycznych, kończy się kodem 0),
3. `idp`, następnie `api`, `agent`, `scheduling`,
4. `app`.

## 7.4 CI

Pipeline CI (GitHub Actions) na każdy pull request: build i testy rozwiązania .NET (`dotnet build`, `dotnet test`, analizatory jako lint), lint, typecheck i testy Angulara (`ng lint`, `tsc --noEmit`, `ng test`) oraz lint, typecheck i testy serwisu agenta (`ruff`, `mypy`, `pytest`). Testy nie wywołują prawdziwego modelu: agent i klient Anthropic są w nich zastępowane atrapami.
