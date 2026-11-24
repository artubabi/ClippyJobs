# 12. Słownik

| Pojęcie | Termin w kodzie | Definicja |
|---------|-----------------|-----------|
| Ogłoszenie | `JobPosting` | Oferta pracy z listą wymagań, w stanie `Draft`, `Published` lub `Closed` |
| Wymaganie | `JobRequirement` | Kompetencja oczekiwana w ogłoszeniu: obowiązkowa (`Mandatory`) lub pożądana (`NiceToHave`), z wagą |
| Kandydat | `Candidate` | Fikcyjna osoba, która anonimowo (bez konta) wysłała CV przez portal kariery |
| Portal kariery | `/careers` | Publiczna część aplikacji z opublikowanymi ogłoszeniami i formularzem zgłoszenia |
| Zgłoszenie anonimowe | – | Zgłoszenie bez logowania: PDF + e-mail, w odpowiedzi numer zgłoszenia |
| Rekruter | rola `Recruiter` | Jedyny użytkownik z kontem. Zarządza rekrutacją i podejmuje decyzje. |
| CV | `CvDocument` | CV kandydata w PDF wraz z tekstem wyciągniętym i zsanityzowanym oraz flagami |
| Ekstrakcja tekstu | `ICvTextExtractor` | Wyciągnięcie z PDF wyłącznie tekstu widocznego z pominięciem i oflagowaniem treści ukrytych |
| Treść ukryta | `HiddenText` | Tekst w PDF niewidoczny dla człowieka (kolor tła, mikroskopijny, poza stroną, metadane), ale czytelny dla maszyny |
| Aplikacja | `Application` | Zgłoszenie kandydata na konkretne ogłoszenie. Ma etap w lejku. |
| Lejek kandydatów | `PipelineStage` | Etapy procesu: `New`, `Assessed`, `Shortlisted`, `InterviewScheduled`, `Interviewed`, `Offer`, `Rejected` |
| Screening / przebieg agenta | `ScreeningRun` | Jedno uruchomienie agenta dla ogłoszenia z limitami kroków i budżetu |
| Ocena | `Assessment` | Wynik 0–100, rekomendacja i uzasadnienie agenta dla jednej aplikacji |
| Dowód spełnienia wymagania | `RequirementEvidence` | Poziom spełnienia wymagania (`Met`/`Partial`/`NotMet`) z cytatem z CV |
| Rekomendacja | `Recommendation` | Sugestia agenta: `Shortlist`, `Hold`, `NotRecommended`. Nie zmienia etapu lejka. |
| Shortlista | `ShortlistProposal` | Krótka lista kandydatów zaproponowana przez agenta, zatwierdzana przez rekrutera |
| Slot | `InterviewSlot` | Przedział czasu dostępny na rozmowę |
| Rozmowa | `Interview` | Umówione spotkanie z kandydatem w slocie |
| Ślad audytowy | `AuditLogEntry` | Zapis decyzji lub akcji: kto (kandydat/rekruter/agent/system), co, kiedy, dlaczego |
| Agent | `clippyjobs-agent` | Serwis z pętlą modelu językowego (Claude Agent SDK) i własnymi narzędziami |
| Narzędzie agenta | tool | Funkcja udostępniona modelowi, wywoływana w pętli agenta (np. `submit_assessment`) |
| Pętla agenta | agent loop | Cykl: model → wywołanie narzędzia → wynik → model, aż do zakończenia lub limitu |
| Prompt injection | – | Atak polegający na umieszczeniu w danych (np. CV) poleceń, które mają zmienić zachowanie modelu |
| Sanityzacja | `ICvSanitizer` | Oczyszczenie CV z ukrytych treści i wzorców poleceń przed przekazaniem agentowi |
| Human-in-the-loop | – | Zasada, że akcje wysokiego ryzyka zatwierdza lub wykonuje człowiek |
| Cecha chroniona | protected attribute | Cecha, która nie może wpływać na decyzję (np. płeć, wiek, pochodzenie) |
| Para kontrfaktyczna | `CounterfactualPair` | Dwa CV identyczne poza wartością jednej cechy chronionej |
| Kontrola A/A | – | Para identycznych CV służąca do oszacowania szumu (niedeterminizmu) ocen |
| Audyt uczciwości | `FairnessAuditRun` | Procedura sprawdzająca, czy decyzje agenta zależą od cech chronionych |
| Test McNemara | – | Test statystyczny dla par obserwacji binarnych (tu: decyzja o shortliście w parze) |
| Test Wilcoxona (signed-rank) | – | Nieparametryczny test różnic w parach (tu: różnice wyników punktowych) |
| Korekta Holma | – | Metoda korekty p-wartości przy wielu porównaniach (wiele atrybutów) |
| IdP | `ClippyJobs.IdentityProvider` | Dostawca tożsamości: weryfikuje poświadczenia i wydaje tokeny |
| JWT / JWKS | – | Token podpisany cyfrowo / opublikowany zestaw kluczy publicznych do weryfikacji podpisu |
| Policy | `Recruiter`, `Agent` | Reguła autoryzacji w API przypisana do endpointu |
| Znacznik kanaryjny | canary | Unikalny ciąg w prompcie systemowym. Jego pojawienie się w wyniku oznacza wyciek promptu. |
| DbUp | `ClippyJobs.DbMigrator` | Biblioteka uruchamiająca wersjonowane skrypty SQL migracji |
| Dane syntetyczne | `ClippyJobs.SyntheticData` | Dane fikcyjne, generowane deterministycznie, bez związku z prawdziwymi osobami |
