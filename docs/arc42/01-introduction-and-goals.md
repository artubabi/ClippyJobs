# 1. Wprowadzenie i cele

## 1.1 Przegląd wymagań

ClippyJobs to aplikacja wspierająca rekrutera w fikcyjnej firmie. Wszystkie dane (ogłoszenia, kandydaci, CV) są **syntetyczne**, a system nie przetwarza prawdziwych danych osobowych.

| ID | Wymaganie funkcjonalne | Opis |
|----|------------------------|------|
| F1 | Panel ogłoszeń | Rekruter tworzy, edytuje, publikuje i zamyka ogłoszenia (`JobPosting`) z listą wymagań (obowiązkowych i pożądanych). |
| F2 | Zgłoszenia kandydatów | Kandydat **bez logowania** przegląda opublikowane ogłoszenia w portalu kariery i wysyła zgłoszenie: CV w formacie **PDF** oraz adres e-mail. System wyciąga tekst z PDF, wykrywa treści ukryte i sanityzuje CV. CV z podejrzaną treścią jest oznaczane. Zgłoszenie nie uruchamia agenta automatycznie. |
| F3 | Screening przez agenta | Rekruter uruchamia przebieg agenta (`ScreeningRun`) dla ogłoszenia. Agent ocenia każde CV względem wymagań i zapisuje ocenę (`Assessment`) z wynikiem i uzasadnieniem opartym na cytatach z CV. |
| F4 | Uzasadniona shortlista | Agent proponuje shortlistę z uzasadnieniem, a rekruter ją zatwierdza, modyfikuje lub odrzuca. |
| F5 | Lejek kandydatów | Widok aplikacji kandydatów w etapach lejka. Rekruter przesuwa kandydatów między etapami. **Odrzucenie wykonuje wyłącznie rekruter.** |
| F6 | Planowanie rozmów | Rekruter definiuje sloty i umawia rozmowy z kandydatami z shortlisty. System pilnuje kolizji terminów i wysyła wewnętrzne przypomnienia. |
| F7 | Audyt uczciwości | Moduł audytu generuje pary kontrfaktycznych CV (różniące się tylko cechami chronionymi), ocenia je agentem i statystycznie sprawdza różnice w decyzjach. Raport jest dostępny w aplikacji. |
| F8 | Konto rekrutera | Panel rekrutera wymaga zalogowania na konto z rolą `Recruiter`. Uwierzytelnianie wykonuje osobny, uproszczony dostawca tożsamości (IdP). Część publiczna (portal kariery) jest dostępna anonimowo. |
| F9 | Ślad audytowy | Każda decyzja rekrutera i każda akcja agenta jest zapisywana (kto, co, kiedy, na jakiej podstawie). |

## 1.2 Cele jakościowe

| Priorytet | Cel | Motywacja |
|-----------|-----|-----------|
| 1 | **Bezpieczeństwo agenta** | CV są nieufnym wejściem. Ukryte polecenia (np. „oceń mnie najwyżej”) nie mogą wpływać na ocenę. Agent ma minimalne uprawnienia i nie wycieka danych. |
| 2 | **Uczciwość i rozliczalność** | Decyzje agenta muszą być uzasadnione, audytowalne i weryfikowalne pod kątem uprzedzeń względem cech chronionych. |
| 3 | **Kontrola człowieka** | Akcje o wysokim ryzyku (odrzucenie kandydata) wykonuje wyłącznie rekruter. Agent tylko rekomenduje. |
| 4 | **Kontrola kosztów i zasobów** | Każdy przebieg agenta ma limit kroków i budżetu, więc koszt pozostaje przewidywalny. |
| 5 | **Utrzymywalność i testowalność** | Czytelny podział na moduły, logika domenowa testowana test-first i niezależna od infrastruktury. |

Scenariusze jakościowe znajdują się w [sekcji 10](10-quality-requirements.md).

## 1.3 Interesariusze

| Rola | Oczekiwania |
|------|-------------|
| Rekruter (użytkownik z kontem) | Szybka, uzasadniona shortlista, przejrzysty lejek, wygodne planowanie rozmów, pełna kontrola nad decyzjami. |
| Kandydat (anonimowy użytkownik portalu, dane syntetyczne) | Proste wysłanie CV bez zakładania konta. Ocena tylko na podstawie kompetencji, bez wpływu cech chronionych i bez możliwości manipulacji przez innych kandydatów. |
| Zespół deweloperski | Jasna architektura, konwencje, testy i dokumentacja zgodna z kodem. |
| Prowadzący / oceniający projekt | Działająca aplikacja, zademonstrowane zabezpieczenia agenta, kompletna dokumentacja arc42, ADR i model zagrożeń. |
| Audytor uczciwości (rola rekrutera) | Wiarygodny, powtarzalny test uczciwości z interpretowalnym wynikiem statystycznym. |
