# ADR-009: Serilog – konsola i plik dzienny z retencją 30 dni

**Status:** Zaakceptowana

## Kontekst
Potrzebne są logi do diagnozy (konsola dla `docker logs`) i trwały ślad na dysku. Logi nie mogą stać się kanałem wycieku danych kandydatów ani promptów.

## Decyzja
- Wszystkie hosty .NET używają Seriloga z sinkiem konsolowym i plikowym (`rollingInterval: Day`, `retainedFileCountLimit: 30`), konfigurowanym w `appsettings.json`.
- Logi są ustrukturyzowane z `CorrelationId`. Treść CV, prompty, odpowiedzi modelu i sekrety są zakazane w logach.
- Serwis agenta (Python) loguje JSON na stdout z tym samym `CorrelationId`.

## Konsekwencje
- (+) Spójna diagnostyka całego przepływu, automatyczna retencja.
- (−) Zakaz logowania treści utrudnia debugowanie zachowania modelu. Do analizy służą zapisane oceny i uzasadnienia w bazie.
