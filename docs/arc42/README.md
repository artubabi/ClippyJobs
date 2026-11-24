# ClippyJobs – dokumentacja architektury (arc42)

ClippyJobs wspiera proces rekrutacji w fikcyjnej firmie. Agent AI analizuje **syntetyczne** CV, dopasowuje je do wymagań ogłoszenia i przygotowuje uzasadnioną krótką listę kandydatów (shortlistę). Rekruter pracuje w aplikacji webowej (panel ogłoszeń, lejek kandydatów, planowanie rozmów) i zawsze sam podejmuje decyzję o odrzuceniu. CV są traktowane jako nieufne wejście, a osobny moduł audytuje decyzje agenta pod kątem uprzedzeń na podstawie par kontrfaktycznych CV.

Dokumentacja opisuje **docelową architekturę systemu** zgodnie z szablonem [arc42](https://arc42.org). Plan implementacji i zadania znajdują się osobno w `docs/analysis/`.

## Spis treści

| # | Sekcja | Zawartość |
|---|--------|-----------|
| 1 | [Wprowadzenie i cele](01-introduction-and-goals.md) | Wymagania, cele jakościowe, interesariusze |
| 2 | [Ograniczenia](02-architecture-constraints.md) | Ograniczenia techniczne, organizacyjne, konwencje |
| 3 | [Kontekst i zakres](03-context-and-scope.md) | Kontekst biznesowy i techniczny |
| 4 | [Strategia rozwiązania](04-solution-strategy.md) | Kluczowe decyzje i podejścia |
| 5 | [Widok bloków budujących](05-building-block-view.md) | Kontenery, moduły Core, agent i narzędzia |
| 6 | [Widok czasu wykonania](06-runtime-view.md) | Najważniejsze scenariusze |
| 7 | [Widok wdrożenia](07-deployment-view.md) | Kontenery Docker, sieci, konfiguracja |
| 8 | [Koncepcje przekrojowe](08-crosscutting-concepts.md) | Domena, persystencja, bezpieczeństwo, model zagrożeń, logowanie |
| 9 | [Decyzje architektoniczne](09-architecture-decisions.md) | Indeks ADR ([adr/](adr/)) |
| 10 | [Wymagania jakościowe](10-quality-requirements.md) | Drzewo jakości, scenariusze |
| 11 | [Ryzyka i dług techniczny](11-risks-and-technical-debt.md) | Ryzyka, mitygacje, otwarte kwestie |
| 12 | [Słownik](12-glossary.md) | Pojęcia domenowe i techniczne |

## Konwencje

- Tekst jest po polsku, a nazwy techniczne (projekty, encje, endpointy, narzędzia) po angielsku, tak jak w kodzie.
- Diagramy są tekstowe ([Mermaid](https://mermaid.js.org)) i renderują się bezpośrednio na GitHubie.
- Dokumentację aktualizujemy razem z kodem. Zmiana architektury wymaga aktualizacji odpowiedniej sekcji, a nowa kluczowa decyzja wymaga nowego ADR.
