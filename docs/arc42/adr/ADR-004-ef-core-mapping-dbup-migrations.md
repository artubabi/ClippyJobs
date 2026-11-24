# ADR-004: EF Core do mapowania, DbUp do migracji

**Status:** Zaakceptowana

## Kontekst
Encje z warstwy Domain mają być mapowane na MS SQL. Schemat bazy powinien być jawny, przeglądalny w PR i niezależny od modelu ORM. Potrzebny jest też powtarzalny seed danych syntetycznych.

## Decyzja
- EF Core (provider SQL Server) mapuje encje Domain przez `IEntityTypeConfiguration<T>` w `Core.Infrastructure`.
- Schemat tworzą wyłącznie skrypty SQL uruchamiane przez DbUp w aplikacji konsolowej `ClippyJobs.DbMigrator`. EF Core Migrations nie są używane.
- Dane syntetyczne to osobna grupa skryptów seed DbUp, włączana flagą `SEED_SYNTHETIC_DATA`.
- Test integracyjny weryfikuje zgodność modelu EF ze schematem po migracjach.

## Konsekwencje
- (+) Pełna kontrola nad SQL, czytelne migracje w code review, migrator uruchamiany jako job przed API.
- (+) Brak osobnego projektu do generowania danych.
- (−) Ryzyko rozjazdu modelu EF i schematu, mitygowane testem integracyjnym.
