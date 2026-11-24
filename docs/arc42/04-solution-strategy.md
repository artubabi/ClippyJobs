# 4. Strategia rozwiązania

## 4.1 Kluczowe decyzje

| Obszar | Decyzja | ADR |
|--------|---------|-----|
| Struktura backendu | Modularny monolit .NET z warstwowym Core (`Domain` → `Application` → `Infrastructure`), funkcjonalności nie-core w osobnych projektach | [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) |
| Agent | Osobny serwis w Pythonie na Claude Agent SDK z własnymi narzędziami (in-process MCP) | [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) |
| Integracja z agentem | Asynchroniczne przebiegi zlecane przez API. Narzędzia agenta to wąskie, ograniczone do przebiegu endpointy API z rolą `Agent`. | [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) |
| Persystencja | EF Core do mapowania encji, DbUp (konsola) wyłącznie do migracji schematu | [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) |
| CV w PDF i dane syntetyczne | Ekstrakcja tekstu z PDF z wykrywaniem treści ukrytych. Biblioteka `ClippyJobs.SyntheticData` generuje PDF-y z szablonów dla seedu i audytu. | [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) |
| Tożsamość | Własny uproszczony IdP wydający JWT RS256, weryfikacja w API przez JWKS i policy | [ADR-005](adr/ADR-005-own-idp-jwt-rs256-jwks.md) |
| Nieufne CV | Wielowarstwowa obrona przed prompt injection: sanityzacja, izolacja danych, walidacja wyjścia, flagi | [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) |
| Kontrola człowieka | Agent tylko rekomenduje. Odrzucenie jest zachowaniem domenowym dostępnym wyłącznie dla rekrutera. | [ADR-007](adr/ADR-007-human-decides-rejection.md) |
| Audyt uczciwości | Deterministyczne pary kontrfaktyczne z szablonów, testy McNemara i Wilcoxona z korektą Holma | [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) |
| Zgłoszenia kandydatów | Publiczny portal w tej samej SPA, anonimowe zgłoszenia (PDF + e-mail), rate limit per IP, brak automatycznego screeningu | [ADR-011](adr/ADR-011-anonymous-candidate-submissions.md) |
| Logowanie | Serilog: konsola i plik dzienny, retencja 30 dni, bez treści CV i promptów | [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) |

## 4.2 Cele jakościowe a podejście

| Cel jakościowy | Podejście |
|----------------|-----------|
| Bezpieczeństwo agenta | Z PDF wyciągany jest tylko tekst widoczny, a treści ukryte są flagowane. CV sanityzowane w Core przed udostępnieniem agentowi. Agent widzi CV tylko jako dane w wydzielonym bloku. Wbudowane narzędzia SDK (Bash, pliki, sieć) wyłączone. Narzędzia własne tylko do odczytu i propozycji, ograniczone do jednego przebiegu. Walidacja wyników po stronie API. Klucz API modelu wyłącznie w kontenerze agenta. |
| Uczciwość i rozliczalność | Ocena per wymaganie z cytatami z CV. Ślad audytowy każdej akcji. Moduł `ClippyJobs.FairnessAudit` z testem kontrfaktycznym i kontrolą szumu (A/A). |
| Kontrola człowieka | Reguły w encji `Application`: przejście do `Rejected` wymaga aktora-rekrutera i uzasadnienia. Brak narzędzia agenta zmieniającego etap lejka. Policy `Recruiter` na endpointach decyzyjnych. |
| Kontrola kosztów | Anonimowe zgłoszenia nie uruchamiają agenta, a screening zleca tylko rekruter. `max_turns` i `max_budget_usd` w każdym przebiegu SDK. Dzienny limit kosztów w API (`ScreeningRun` nie startuje po przekroczeniu). Timeout przebiegu pilnowany przez scheduling. |
| Utrzymywalność i testowalność | Rich entities testowane jednostkowo bez infrastruktury. Porty w Domain z możliwością podmiany (fake agent w testach). Małe serwisy aplikacyjne. |

## 4.3 Podejście technologiczne

- **Backend:** ASP.NET Core 10 minimal API, EF Core (SQL Server provider), DbUp, Serilog.
- **Frontend:** Angular (standalone components): trasy publiczne (`/careers`) i panel rekrutera za guardem uwierzytelnienia. Komunikacja z API przez `HttpClient` z interceptorem JWT.
- **Agent:** Python, `claude-agent-sdk`, model **Claude Sonnet** (konfigurowalny), lekki serwer HTTP (FastAPI) przyjmujący zlecenia przebiegów.
- **PDF:** ekstrakcja tekstu z informacją o kolorze, rozmiarze i położeniu znaków (np. PdfPig) w `Core.Infrastructure`. Generowanie PDF z szablonów (np. QuestPDF) w `ClippyJobs.SyntheticData`.
- **Statystyka audytu:** implementacja testów McNemara (dokładny dwumianowy) i Wilcoxona (signed-rank) w .NET w `ClippyJobs.FairnessAudit`, testowana na znanych przykładach.
- **Uruchomienie:** `docker compose` (aplikacja, API, IdP, agent, MS SQL, migrator jako job jednorazowy).
