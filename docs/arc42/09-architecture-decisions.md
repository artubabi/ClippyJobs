# 9. Decyzje architektoniczne

Kluczowe decyzje są zapisane jako krótkie ADR (Status / Kontekst / Decyzja / Konsekwencje) w katalogu [adr/](adr/). Nowa decyzja to nowy plik z kolejnym numerem. Zmiana decyzji to nowy ADR, a stary dostaje status „Zastąpiona przez ADR-xxx”.

| ADR | Tytuł | Status |
|-----|-------|--------|
| [ADR-001](adr/ADR-001-modular-core-clean-architecture.md) | Modularny Core w warstwach Domain / Application / Infrastructure | Zaakceptowana |
| [ADR-002](adr/ADR-002-agent-python-claude-agent-sdk.md) | Agent jako osobny serwis Python na Claude Agent SDK | Zaakceptowana |
| [ADR-003](adr/ADR-003-api-agent-communication-and-tool-permissions.md) | Komunikacja API ↔ agent i uprawnienia narzędzi | Zaakceptowana |
| [ADR-004](adr/ADR-004-ef-core-mapping-dbup-migrations.md) | EF Core do mapowania, DbUp do migracji schematu | Zaakceptowana |
| [ADR-005](adr/ADR-005-own-idp-jwt-rs256-jwks.md) | Własny uproszczony IdP, JWT RS256 i JWKS | Zaakceptowana |
| [ADR-006](adr/ADR-006-cv-as-untrusted-input.md) | CV jako nieufne wejście – obrona w głąb przed prompt injection | Zaakceptowana |
| [ADR-007](adr/ADR-007-human-decides-rejection.md) | Decyzja o odrzuceniu zawsze należy do rekrutera | Zaakceptowana |
| [ADR-008](adr/ADR-008-fairness-audit-counterfactual-templates-stat-tests.md) | Audyt uczciwości – kontrfakty z szablonów i testy statystyczne | Zaakceptowana |
| [ADR-009](adr/ADR-009-serilog-console-and-daily-file.md) | Serilog – konsola i plik dzienny z retencją 30 dni | Zaakceptowana |
| [ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md) | CV w PDF i biblioteka danych syntetycznych | Zaakceptowana |
| [ADR-011](adr/ADR-011-anonymous-candidate-submissions.md) | Anonimowe zgłoszenia kandydatów przez publiczny portal | Zaakceptowana |
