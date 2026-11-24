# ADR-010: CV w PDF i biblioteka danych syntetycznych

**Status:** Zaakceptowana

## Kontekst
Rekruter wgrywa CV jako pliki PDF. PDF to dodatkowa powierzchnia ataku: ukryty tekst (biały, mikroskopijny, poza stroną, w metadanych) jest czytelny dla maszyny, ale niewidoczny dla człowieka, a sam plik może być złośliwy. Dane demonstracyjne i warianty kontrfaktyczne audytu uczciwości powinny przechodzić tę samą ścieżkę co CV wgrane przez rekrutera. Inaczej audyt nie obejmowałby ekstrakcji z PDF.

## Decyzja
- CV przyjmujemy jako PDF z limitami (domyślnie 5 MB, 10 stron, limit czasu parsowania). PDF zaszyfrowane, z JavaScriptem lub osadzonymi plikami są odrzucane.
- Port `ICvTextExtractor` (Domain) z implementacją w `Core.Infrastructure` wyciąga tylko tekst widoczny, a treści ukryte pomija i oznacza flagą `HiddenText`. Wynik trafia następnie do `ICvSanitizer`.
- Nowa biblioteka `ClippyJobs.SyntheticData` (nie-core) zawiera szablony CV, słowniki, renderowanie do PDF, generator wariantów kontrfaktycznych i seeder.
- Seed danych demonstracyjnych **nie jest częścią skryptów DbUp**. Uruchamia go `ClippyJobs.DbMigrator` po migracjach (flaga `SEED_SYNTHETIC_DATA`), a dane są zapisywane przez serwisy `Core.Application`.
- `ClippyJobs.FairnessAudit` korzysta z tej samej biblioteki do budowy par.

## Konsekwencje
- (+) Seed, demonstracja ataków i audyt testują pełną ścieżkę: PDF → ekstrakcja → sanityzacja → agent.
- (+) Jedno źródło szablonów i słowników dla seedu i audytu.
- (−) Dodatkowy projekt i zależności od bibliotek PDF (ekstrakcja i generowanie) do aktualizowania.
- (−) Skany bez warstwy tekstowej nie są obsługiwane (brak OCR).
