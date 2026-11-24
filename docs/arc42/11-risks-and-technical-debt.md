# 11. Ryzyka i dług techniczny

## 11.1 Ryzyka

| ID | Ryzyko | Prawdopodobieństwo / wpływ | Mitygacja |
|----|--------|----------------------------|-----------|
| R1 | **Nowe techniki prompt injection** omijają sanitizer | Wysokie / średni | Obrona w głąb (ADR-006): izolacja danych, ograniczone narzędzia, walidacja wyjścia, decyzja człowieka. Korpus ataków rozwijany razem z testami. |
| R2 | **Niedeterminizm modelu** zaburza test uczciwości (różnice wynikają z szumu, nie z atrybutu) | Wysokie / wysoki | Powtórzenia N, agregacja, kontrola A/A, próg efektu praktycznego, raport „niewystarczająca moc” |
| R3 | **Fałszywe alarmy sanitizera** (CV o tematyce AI/bezpieczeństwa) | Średnie / niski | Flaga nie blokuje oceny, tylko kieruje ją do przeglądu. Oryginał CV jest dostępny dla rekrutera. |
| R4 | **Koszty modelu** przy audycie (pary × 2 × N) | Średnie / średni | Budżet audytu, limity przebiegu, mniejszy model do audytu konfigurowalny |
| R5 | **Zbyt wąskie słowniki atrybutów** dają fałszywe poczucie braku uprzedzeń | Średnie / wysoki | Raport opisuje zakres testu (atrybuty, wartości, liczbę par). Słowniki są wersjonowane w `ClippyJobs.SyntheticData`. |
| R6 | **Rozjazd modelu EF i schematu DbUp** | Średnie / średni | Test integracyjny po migracjach w CI |
| R7 | **Zmiany API Claude Agent SDK** (szybko rozwijana biblioteka) | Średnie / średni | Przypięta wersja, izolacja w jednym serwisie, testy konfiguracji narzędzi i limitów |
| R8 | **Niedostępność Anthropic API** | Niskie / średni | Retry z backoffem, status `Failed` z możliwością ponowienia. System działa dalej bez agenta (lejek, rozmowy). |
| R9 | **Halucynacje agenta** (kompetencje, których nie ma w CV) | Średnie / wysoki | Wymagane dosłowne cytaty z CV, walidacja w API, decyzja rekrutera |
| R10 | **Wyciek sekretów** do repozytorium | Niskie / wysoki | `.env` w `.gitignore`, `.env.example` bez wartości, skan sekretów w CI |
| R11 | **Złośliwy lub nietypowy PDF** (exploit parsera, ukryta treść niewykryta przez ekstraktor, skany bez warstwy tekstowej) | Średnie / średni | Limity i odrzucanie aktywnej treści, flagowanie, PDF bez tekstu odrzucany z komunikatem (brak OCR), aktualizacje biblioteki PDF |
| R12 | **Spam i fałszywe zgłoszenia** przez anonimowy portal (obejście limitu wieloma IP) | Średnie / niski | Rate limit, limity pliku, brak auto-screeningu, przegląd rekrutera. Możliwość dodania CAPTCHA później. |
| R13 | **Przetwarzanie pełnego CV przez agenta** (dane osobowe trafiają do modelu) | Niskie / średni | Założenie izolowanego środowiska (2.3), dane wyłącznie syntetyczne, izolacja sieciowa agenta. Przy prawdziwych danych potrzebna byłaby redakcja PII. |

## 11.2 Dług techniczny (świadome uproszczenia)

| ID | Uproszczenie | Konsekwencja |
|----|--------------|--------------|
| D1 | Własny IdP z jednym kontem rekrutera, bez MFA i refresh tokenów | Nie nadaje się do produkcji. Wymiana na standardowy IdP (OIDC) jest możliwa bez zmian w policy API. |
| D2 | Brak kont kandydatów, podglądu statusu i powiadomień e-mail | Kandydat dostaje tylko numer zgłoszenia. Rekruter kontaktuje się poza systemem, a przypomnienia są widoczne tylko w aplikacji. |
| D6 | Brak weryfikacji e-maila i CAPTCHA w portalu | Możliwe fałszywe zgłoszenia (R12) |
| D3 | Polling statusu przebiegu zamiast push (SignalR/SSE) | Większe opóźnienie i ruch, akceptowalne przy jednym użytkowniku |
| D4 | Sanitizer regułowy | Ograniczona skuteczność wobec nowych ataków (R1) |
| D5 | Audyt uczciwości tylko na szablonowych CV syntetycznych | Wynik nie przenosi się wprost na rzeczywiste CV |

## 11.3 Rozstrzygnięte kwestie

| ID | Kwestia | Decyzja |
|----|---------|---------|
| O1 | Format wejściowy CV | **PDF**. Dane syntetyczne i warianty audytu są generowane jako PDF ([ADR-010](adr/ADR-010-pdf-cv-and-synthetic-data-library.md)). |
| O2 | Progi alarmu audytu uczciwości | **Wartości domyślne** z [8.8](08-crosscutting-concepts.md#88-audyt-uczciwości--koncepcja) |
| O3 | Model agenta | **Claude Sonnet** dla screeningu i audytu (`AGENT_MODEL`) |
| O4 | Sposób przyjmowania CV | Kandydat wysyła CV **anonimowo** (bez logowania) przez portal: PDF + e-mail ([ADR-011](adr/ADR-011-anonymous-candidate-submissions.md)) |
| O5 | Dane osobowe w CV a agent | Agent przetwarza **pełne** zsanityzowane CV przy założeniu izolowanego środowiska ([2.3](02-architecture-constraints.md#23-założenia)) |
