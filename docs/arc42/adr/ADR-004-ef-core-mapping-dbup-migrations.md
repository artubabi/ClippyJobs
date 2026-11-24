# ADR-004: EF Core do mapowania, DbUp do migracji schematu

**Status:** Zaakceptowana

## Kontekst
Encje z warstwy Domain mają być mapowane na MS SQL. Schemat bazy powinien być jawny, przeglądalny w PR i niezależny od modelu ORM. 

## Decyzja
- EF Core (provider SQL Server) mapuje encje Domain przez `IEntityTypeConfiguration<T>` w `Core.Infrastructure`.
- Schemat tworzą wyłącznie skrypty SQL uruchamiane przez DbUp w aplikacji konsolowej `ClippyJobs.DbMigrator`. EF Core Migrations nie są używane.
- Skrypty DbUp zawierają wyłącznie schemat. Seed danych syntetycznych nie jest częścią DbUp (patrz [ADR-010](ADR-010-pdf-cv-and-synthetic-data-library.md)).
- Test integracyjny weryfikuje zgodność modelu EF ze schematem po migracjach.

## Konsekwencje
- (+) Pełna kontrola nad SQL, czytelne migracje w code review, migrator uruchamiany jako job przed API.
- (−) Ryzyko rozjazdu modelu EF i schematu, mitygowane testem integracyjnym.
