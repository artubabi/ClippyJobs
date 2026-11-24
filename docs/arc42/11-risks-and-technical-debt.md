# 11. Ryzyka i dług techniczny

## 11.1 Ryzyka

| ID | Ryzyko | Prawdopodobieństwo / wpływ | Mitygacja |
|----|--------|----------------------------|-----------|
| R1 | **Nowe techniki prompt injection** omijają sanitizer | Wysokie / średni | Obrona w głąb (ADR-006): izolacja danych, ograniczone narzędzia, walidacja wyjścia, decyzja człowieka. Korpus ataków rozwijany razem z testami. |
| R2 | **Niedeterminizm modelu** zaburza test uczciwości (różnice wynikają z szumu, nie z atrybutu) | Wysokie / wysoki | Powtórzenia N, agregacja, kontrola A/A, próg efektu praktycznego, raport „niewystarczająca moc” |
| R3 | **Fałszywe alarmy sanitizera** (CV o tematyce AI/bezpieczeństwa) | Średnie / niski | Flaga nie blokuje oceny, tylko kieruje ją do przeglądu. Oryginał CV jest dostępny dla rekrutera. |
| R4 | **Koszty modelu** przy audycie (pary × 2 × N) | Średnie / średni | Budżet audytu, limity przebiegu, mniejszy model do audytu konfigurowalny |
| R5 | **Zbyt wąskie słowniki atrybutów** dają fałszywe poczucie braku uprzedzeń | Średnie / wysoki | Raport opisuje zakres testu (atrybuty, wartości, liczbę par). Słowniki są wersjonowane w skryptach seed. |
| R6 | **Rozjazd modelu EF i schematu DbUp** | Średnie / średni | Test integracyjny po migracjach w CI |
| R7 | **Zmiany API Claude Agent SDK** (szybko rozwijana biblioteka) | Średnie / średni | Przypięta wersja, izolacja w jednym serwisie, testy konfiguracji narzędzi i limitów |
| R8 | **Niedostępność Anthropic API** | Niskie / średni | Retry z backoffem, status `Failed` z możliwością ponowienia. System działa dalej bez agenta (lejek, rozmowy). |
| R9 | **Halucynacje agenta** (kompetencje, których nie ma w CV) | Średnie / wysoki | Wymagane dosłowne cytaty z CV, walidacja w API, decyzja rekrutera |
| R10 | **Wyciek sekretów** do repozytorium | Niskie / wysoki | `.env` w `.gitignore`, `.env.example` bez wartości, skan sekretów w CI |

## 11.2 Dług techniczny (świadome uproszczenia)

| ID | Uproszczenie | Konsekwencja |
|----|--------------|--------------|
| D1 | Własny IdP z jednym kontem rekrutera, bez MFA i refresh tokenów | Nie nadaje się do produkcji. Wymiana na standardowy IdP (OIDC) jest możliwa bez zmian w policy API. |
| D2 | Brak powiadomień zewnętrznych (e-mail) i portalu kandydata | Przypomnienia są widoczne tylko w aplikacji |
| D3 | Polling statusu przebiegu zamiast push (SignalR/SSE) | Większe opóźnienie i ruch, akceptowalne przy jednym użytkowniku |
| D4 | Sanitizer regułowy | Ograniczona skuteczność wobec nowych ataków (R1) |
| D5 | Audyt uczciwości tylko na szablonowych CV syntetycznych | Wynik nie przenosi się wprost na rzeczywiste CV |

## 11.3 Otwarte kwestie

| ID | Kwestia | Stan |
|----|---------|------|
| O1 | Format wejściowy CV: tylko tekst/Markdown czy także PDF/DOCX (ekstrakcja tekstu jako dodatkowa powierzchnia ataku) | Do decyzji. Dokumentacja zakłada tekst/Markdown. |
| O2 | Dokładne progi alarmu audytu (efekt praktyczny, N, minimalna liczba par) | Wartości domyślne w [8.8](08-crosscutting-concepts.md#88-audyt-uczciwości--koncepcja), do kalibracji po pierwszych przebiegach |
| O3 | Wybór modelu (jakość vs koszt) dla screeningu i audytu | Konfigurowalny (`AGENT_MODEL`), do ustalenia |
