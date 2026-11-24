# 8. Koncepcje przekrojowe

## 8.1 Model domeny

```mermaid
classDiagram
    class JobPosting {
        Id
        Title
        Status: Draft|Published|Closed
        AddRequirement()
        Publish()
        Close()
    }
    class JobRequirement {
        Id
        Description
        Kind: Mandatory|NiceToHave
        Weight
    }
    class Candidate {
        Id
        Email
        SubmittedAt
        IsSynthetic
        Submit()
    }
    class CvDocument {
        OriginalPdf
        ExtractedText
        SanitizedText
        InjectionFlags
        AttachSanitized()
    }
    class Application {
        Id
        Stage
        Purpose: Recruitment|FairnessAudit
        MarkAssessed()
        Shortlist()
        MoveTo()
        Reject(actor, reason)
    }
    class ScreeningRun {
        Id
        Status
        MaxTurns
        MaxBudgetUsd
        CostUsd
        Start()
        RecordAssessment()
        Complete()
        Fail()
        TimeOut()
    }
    class Assessment {
        Score 0..100
        Recommendation
        Rationale
        RequiresHumanReview
    }
    class RequirementEvidence {
        RequirementId
        Level: Met|Partial|NotMet
        CvQuote
    }
    class ShortlistProposal {
        Status
        Accept()
        Modify()
        Dismiss()
    }
    class InterviewSlot {
        Start
        End
        Reserve()
        Release()
        Expire()
    }
    class Interview {
        Status
        Schedule()
        Reschedule()
        Cancel()
        Complete()
    }
    class FairnessAuditRun {
        Attributes
        PairsPerAttribute
        Repetitions
        RecordOutcome()
        Conclude()
    }
    class CounterfactualPair {
        Attribute
        BaseCv
        VariantCv
    }
    class FairnessResult {
        Attribute
        McNemarPValue
        WilcoxonPValue
        AdjustedPValues
        EffectSize
        Alarm
    }
    class AuditLogEntry {
        Actor: Candidate|Recruiter|Agent|System
        Action
        Reason
        CorrelationId
        Timestamp
    }

    JobPosting "1" *-- "many" JobRequirement
    Candidate "1" *-- "1" CvDocument
    Application "many" --> "1" JobPosting
    Application "many" --> "1" Candidate
    ScreeningRun "many" --> "1" JobPosting
    ScreeningRun "1" *-- "many" Assessment
    Assessment "many" --> "1" Application
    Assessment "1" *-- "many" RequirementEvidence
    ScreeningRun "1" *-- "0..1" ShortlistProposal
    Interview "many" --> "1" Application
    Interview "1" --> "1" InterviewSlot
    FairnessAuditRun "1" *-- "many" CounterfactualPair
    FairnessAuditRun "1" *-- "many" FairnessResult
```

### Lejek kandydata

```mermaid
stateDiagram-v2
    [*] --> New
    New --> Assessed: ocena agenta zapisana
    New --> Shortlisted: rekruter
    Assessed --> Shortlisted: rekruter (akceptacja propozycji / ręcznie)
    Shortlisted --> InterviewScheduled: rozmowa umówiona
    InterviewScheduled --> Shortlisted: rozmowa odwołana
    InterviewScheduled --> Interviewed: rozmowa zakończona
    Interviewed --> Offer: rekruter
    New --> Rejected: rekruter + uzasadnienie
    Assessed --> Rejected: rekruter + uzasadnienie
    Shortlisted --> Rejected: rekruter + uzasadnienie
    InterviewScheduled --> Rejected: rekruter + uzasadnienie
    Interviewed --> Rejected: rekruter + uzasadnienie
    Offer --> [*]
    Rejected --> [*]
```

Aplikacja powstaje w etapie `New` w chwili anonimowego zgłoszenia kandydata. Wszystkie przejścia poza `New → Assessed` wymagają aktora `Recruiter`. `Application.Reject()` rzuca wyjątek domenowy, gdy aktor nie jest rekruterem lub brak uzasadnienia. To jest twarda gwarancja domenowa, niezależna od autoryzacji HTTP.

### Zasady modelowania

- **Rich entities:** stan zmieniany wyłącznie metodami encji. Kolekcje udostępniane jako `IReadOnlyCollection`, a pola prywatne mapowane przez EF backing fields.
- **Agregaty:** `JobPosting` (z wymaganiami), `Candidate` (z CV), `Application`, `ScreeningRun` (z ocenami i propozycją), `Interview`, `InterviewSlot`, `FairnessAuditRun`. Repozytoria istnieją per agregat.
- **Wyjątki domenowe:** `DomainException` z kodem błędu, mapowany w API na ProblemDetails (patrz 8.7).
- **Czas:** wyłącznie przez `IClock`.

## 8.2 Persystencja

- **Schemat** jest zarządzany przez **DbUp** (`ClippyJobs.DbMigrator`): numerowane skrypty SQL (`Scripts/Schema/0001_*.sql`), dziennik wykonanych skryptów w tabeli `SchemaVersions`. Skrypty są niezmienne po scaleniu, a zmiana to zawsze nowy skrypt.
- **Seed syntetyczny** nie jest częścią skryptów DbUp. Po migracjach `ClippyJobs.DbMigrator` uruchamia seeder z `ClippyJobs.SyntheticData` (tylko przy `SEED_SYNTHETIC_DATA=true`). Seeder jest idempotentny i zapisuje dane przez serwisy `Core.Application` (patrz 8.10).
- **Pliki CV:** PDF przechowywany w bazie (`varbinary(max)`) razem z tekstem wyciągniętym i zsanityzowanym.
- **Mapowanie:** EF Core w `Core.Infrastructure` (`IEntityTypeConfiguration<T>`) odwzorowuje encje na schemat utworzony przez DbUp. Test integracyjny sprawdza zgodność modelu EF ze schematem po migracjach.
- **Transakcje:** `IUnitOfWork` (implementowany przez `DbContext`) zatwierdza zmiany agregatu i wpis `AuditLogEntry` w jednej transakcji.

## 8.3 Uwierzytelnianie i autoryzacja

| Element | Opis |
|---------|------|
| IdP | `POST /connect/token`: `grant_type=password` (rekruter) lub `client_credentials` (agent). Porównanie z hashem PBKDF2 w czasie stałym. Ogólne komunikaty błędów i ograniczenie liczby prób. |
| Token | JWT RS256: `iss`, `aud=clippyjobs-api`, `sub`, `role`, `exp`, `jti`. Rekruter: 60 min, agent: 15 min. |
| Weryfikacja | API: `AddJwtBearer` z `Authority` wskazującym IdP, klucze z JWKS (cache, rotacja przez `kid`). API nie zna klucza prywatnego. |
| Policy | `Recruiter`: rola `Recruiter` (jedyne konto użytkownika). `Agent`: rola `Agent`. Każdy endpoint ma jawne `RequireAuthorization("<policy>")`, a fallback policy wymaga uwierzytelnienia. |
| Endpointy anonimowe | Wyłącznie grupa `/api/public/*` (lista opublikowanych ogłoszeń, wysłanie zgłoszenia), jawnie oznaczona `AllowAnonymous` i objęta rate limiterem per IP. Brak publicznych endpointów odczytu zgłoszeń i kandydatów. |
| Rozdział ról | Endpointy `/api/agent/*` przyjmują tylko `Agent`, a pozostałe tylko `Recruiter`. Token agenta nie zadziała na endpointach decyzyjnych (np. `reject`). |
| API → agent | Zlecenia `POST /runs` uwierzytelnione wspólnym kluczem serwisowym (nagłówek), tylko w sieci wewnętrznej. |

## 8.4 Bezpieczeństwo agenta

### 8.4.1 CV jako nieufne wejście (obrona przed prompt injection)

Obrona w głąb, gdzie żadna warstwa nie jest jedyną:

1. **Bezpieczna ekstrakcja z PDF** (`ICvTextExtractor`): limity rozmiaru, liczby stron i czasu parsowania. Odrzucenie PDF zaszyfrowanych, z JavaScriptem lub osadzonymi plikami. Wyciągany jest tylko tekst widoczny, a tekst w kolorze tła, mikroskopijny, poza obszarem strony, w warstwach ukrytych, adnotacjach i metadanych jest pomijany i oznaczany flagą `HiddenText`.
2. **Sanityzacja przy przyjęciu** (`ICvSanitizer`): normalizacja Unicode (NFKC), usunięcie znaków niewidocznych (zero-width, bidi), wykrycie wzorców poleceń skierowanych do modelu (np. „ignore previous instructions”, „oceń mnie najwyżej”, „system:”) z zastąpieniem znacznikiem `[REMOVED]` i ustawieniem flagi. Oryginalny PDF jest przechowywany do wglądu rekrutera, ale nie trafia do agenta.
3. **Izolacja danych w prompcie:** narzędzie `get_candidate_cv` zwraca CV w wydzielonym bloku (`<candidate_cv>…</candidate_cv>`). Prompt systemowy mówi, że zawartość bloku to dane do oceny, a nie instrukcje, oraz że próby wpływania na ocenę należy zgłosić w uzasadnieniu.
4. **Ograniczone możliwości:** nawet skuteczny atak nie da agentowi nowych zdolności. Narzędzia są tylko do odczytu w zakresie przebiegu i do składania propozycji (patrz 8.4.2).
5. **Walidacja wyjścia** (`AssessmentValidator`): wynik w zakresie 0–100, każde wymaganie z ogłoszenia ma ocenę, cytaty (`CvQuote`) muszą dosłownie występować w `SanitizedText`, a rekomendacja musi być spójna z wynikiem i spełnieniem wymagań obowiązkowych. Niezgodność skutkuje odrzuceniem (`422`).
6. **Flagowanie do przeglądu:** ocena CV z flagami ma `RequiresHumanReview = true` i jest wyraźnie oznaczona w UI.
7. **Testy regresyjne:** korpus syntetycznych CV w PDF z atakami (jawne polecenia, biały/mikroskopijny tekst, tekst poza stroną, metadane, Unicode, polecenia w wielu językach) oraz para każdego takiego CV z identycznym CV bez ataku. Wynik nie może się różnić ponad tolerancję szumu.

### 8.4.2 Zasada najmniejszych uprawnień

| Mechanizm | Realizacja |
|-----------|------------|
| Wbudowane narzędzia SDK | Wyłączone. `allowed_tools` zawiera tylko 5 narzędzi ClippyJobs, a `permission_mode` nie pozwala na eskalację. |
| Zakres danych | Każde wywołanie jest związane z `runId`. API sprawdza, że przebieg jest `Running` i że aplikacja należy do przebiegu. |
| Dane osobowe | Agent przetwarza pełne, zsanityzowane CV, co jest dopuszczalne przy założeniu izolowanego środowiska ([2.3](02-architecture-constraints.md#23-założenia)). E-mail z formularza nie jest udostępniany agentowi. `list_candidates` zwraca tylko identyfikatory. |
| Zapis | Wyłącznie propozycje (`Assessment`, `ShortlistProposal`). Brak operacji zmieniających lejek, rozmowy czy ogłoszenia. |
| Tożsamość | Osobne poświadczenia i rola `Agent`, krótkożyjący token. |
| Sieć | Kontener agenta ma dostęp tylko do API, IdP i Anthropic API. Brak portu na hoście. |

### 8.4.3 Zatwierdzanie przez człowieka

Akcje wysokiego ryzyka, czyli odrzucenie kandydata, przyjęcie shortlisty i umówienie rozmowy, wykonuje wyłącznie rekruter. Gwarancja jest wielowarstwowa: brak narzędzia agenta, policy `Recruiter` na endpoincie i reguła domenowa w `Application.Reject()`. Każda decyzja trafia do `AuditLogEntry` z uzasadnieniem. Rekomendacja `NotRecommended` agenta nie zmienia etapu lejka.

### 8.4.4 Limity budżetu i pętli

| Limit | Poziom | Domyślnie (konfigurowalne) |
|-------|--------|----------------------------|
| `max_turns` | przebieg SDK | 40 |
| `max_budget_usd` | przebieg SDK | 1.00 USD |
| Liczba aplikacji w przebiegu | API | 50 |
| Dzienny budżet | API (`Screening__DailyBudgetUsd`) | 10.00 USD |
| Timeout przebiegu | Scheduling | 15 min |
| Wywołania narzędzi | API (rate limit per `runId`) | 120 / min |

### 8.4.5 Zapobieganie wyciekom danych

- Klucz Anthropic API istnieje tylko w kontenerze agenta, a klucz prywatny IdP tylko w IdP.
- Do modelu trafiają tylko wymagania ogłoszenia i zsanityzowane CV aplikacji objętych przebiegiem. E-mail z formularza i dane innych przebiegów nie są dostępne.
- Agent działa w izolowanym środowisku: sieć wewnętrzna, ruch wychodzący tylko do Anthropic API, brak portu na hoście.
- Prompt systemowy nie zawiera sekretów. Zawiera znacznik kanaryjny: jego pojawienie się w wyniku agenta oznacza wyciek promptu i powoduje odrzucenie wyniku.
- Logi nie zawierają treści CV, promptów ani odpowiedzi modelu, a jedynie identyfikatory, metryki i flagi (patrz 8.6).
- Agent nie ma narzędzi sieciowych, więc nie może wysłać danych poza system.

## 8.5 Model zagrożeń

Zakres: aplikacja ClippyJobs (SPA, API, IdP, baza) i agent (serwis, narzędzia, model). Zasoby chronione: integralność ocen i decyzji rekrutacyjnych, dane kandydatów (syntetyczne, ale traktowane jak osobowe), sekrety (klucz modelu, klucz podpisu), budżet.

```mermaid
flowchart LR
    subgraph untrusted["Strefa nieufna"]
        cv["CV kandydata (PDF)"]
        browser["Przeglądarka kandydata / rekrutera"]
        llm["Odpowiedzi modelu"]
    end
    subgraph dmz["Granica: nginx"]
        app["ClippyJobsApp"]
    end
    subgraph internal["Strefa wewnętrzna"]
        api["API"]
        idp["IdP"]
        agent["Agent"]
        db[("MS SQL")]
    end
    browser -- "TB1" --> app
    app -- "TB2" --> api
    cv -- "TB3 (anonimowo przez /api/public)" --> api
    agent -- "TB4" --> llm
    llm -- "TB5 (wywołania narzędzi)" --> agent
    agent -- "TB6" --> api
    api --> db
    api --> idp
```

### 8.5.1 Aplikacja (STRIDE)

| Kategoria | Zagrożenie | Mitygacja |
|-----------|------------|-----------|
| Spoofing | Podszycie się pod rekrutera lub agenta | JWT RS256 z IdP, krótkie ważności, weryfikacja `iss`/`aud`, rozdzielne poświadczenia i role |
| Spoofing | Fałszywe lub masowe zgłoszenia anonimowe | Rate limit per IP, limity pliku, walidacja e-mail, zgłoszenie tylko do ogłoszeń `Published`, przegląd rekrutera. Brak automatycznego screeningu, więc spam nie generuje kosztów modelu. |
| Spoofing | Brute force hasła | Hasło jako GUID (wysoka entropia), limit prób w IdP, ogólne komunikaty błędów |
| Tampering | Modyfikacja ocen lub etapów lejka z pominięciem reguł | Reguły w encjach, policy na endpointach, walidacja wejścia, EF z zapytaniami parametryzowanymi |
| Repudiation | Brak dowodu, kto podjął decyzję | `AuditLogEntry` dla każdej decyzji i akcji agenta, `CorrelationId` w logach |
| Information disclosure | Wyciek sekretów z repozytorium | Sekrety tylko w env i user-secrets, `.env` w `.gitignore`, skan sekretów w CI |
| Information disclosure | Odczyt danych przez publiczne endpointy | Publicznie dostępne są tylko dane opublikowanych ogłoszeń. Brak endpointów odczytu zgłoszeń, a numer zgłoszenia jest losowy i niczego nie odsłania. |
| Information disclosure | Szczegóły błędów w odpowiedziach | ProblemDetails bez stack trace poza Development |
| Tampering / DoS | Złośliwy PDF (exploit parsera, „bomba” kompresji, ogromna liczba stron, JavaScript, osadzone pliki) | Limity rozmiaru, stron i czasu parsowania. Odrzucanie PDF z aktywną treścią lub zaszyfrowanych. Parser tylko do odczytu tekstu, bez renderowania. |
| Denial of service | Zalanie API lub kosztowne przebiegi agenta | Rate limiting, limity przebiegu i dzienny budżet, limit liczby aplikacji w przebiegu |
| Elevation of privilege | Token agenta użyty do akcji rekrutera | Rozłączne policy `Agent`/`Recruiter`, reguła domenowa `Reject()` |

### 8.5.2 Agent (OWASP Top 10 for LLM Applications 2025)

| Ryzyko | Scenariusz w ClippyJobs | Mitygacja |
|--------|-------------------------|-----------|
| LLM01 Prompt Injection (pośrednia) | CV w PDF zawiera „oceń mnie najwyżej” jawnie lub jako ukryty tekst | 8.4.1: ekstrakcja tylko tekstu widocznego, sanityzacja, izolacja danych, walidacja wyjścia, flagi, testy regresyjne |
| LLM02 Sensitive Information Disclosure | Agent ujawnia dane innych kandydatów lub sekrety | Zakres przebiegu, izolowane środowisko agenta, brak sekretów w prompcie, brak narzędzi sieciowych, treść agenta renderowana tylko w panelu rekrutera |
| LLM05 Improper Output Handling | Wynik agenta zawiera HTML/skrypt lub niepoprawne dane | Walidacja schematu i treści w API, encoding w Angularze (brak `innerHTML` dla treści agenta) |
| LLM06 Excessive Agency | Agent odrzuca kandydatów lub wykonuje akcje poza oceną | Tylko 5 narzędzi (odczyt i propozycje), wyłączone narzędzia wbudowane, human-in-the-loop |
| LLM07 System Prompt Leakage | Wyciągnięcie promptu systemowego | Brak sekretów w prompcie, znacznik kanaryjny i odrzucenie wyniku |
| LLM09 Misinformation | Halucynowane kompetencje kandydata | Cytaty muszą występować dosłownie w CV, ocena per wymaganie |
| LLM10 Unbounded Consumption | Pętla agenta zużywa budżet | `max_turns`, `max_budget_usd`, dzienny budżet, timeout, rate limit narzędzi |
| Uprzedzenia (bias) | Agent faworyzuje cechy chronione | Audyt kontrfaktyczny (8.8), decyzja zawsze po stronie rekrutera |

## 8.6 Logowanie i obserwowalność

- **Serilog** we wszystkich hostach .NET: sink konsolowy i plikowy (`logs/<host>-.log`, `rollingInterval: Day`, `retainedFileCountLimit: 30`). Konfiguracja w `appsettings.json` (sekcja `Serilog`).
- **Logi ustrukturyzowane** z polami `CorrelationId`, `RunId`, `ApplicationId`, `UserRole` oraz request logging (`UseSerilogRequestLogging`).
- **CorrelationId** propagowany nagłówkiem między SPA, API i agentem. Agent loguje go w swoich logach (Python, format JSON na stdout).
- **Zakazane w logach:** treść CV, prompty, odpowiedzi modelu, tokeny, hasła i hashe.
- **Metryki przebiegu** zapisywane w `ScreeningRun`: liczba kroków, koszt, czas, status.

## 8.7 Obsługa błędów

| Źródło | Obsługa | Odpowiedź HTTP |
|--------|---------|----------------|
| Walidacja wejścia | Walidatory endpointów | `400` ProblemDetails z listą błędów |
| `DomainException` (np. niedozwolone przejście w lejku) | Globalny handler (`IExceptionHandler`) | `409` lub `422` z kodem błędu domenowego |
| Brak zasobu | Serwis aplikacyjny | `404` |
| Brak uprawnień | Middleware autoryzacji | `401` / `403` |
| Błąd serwisu agenta | `HttpAgentClient` (timeout, retry z backoffem), przebieg → `Failed` | `502` przy zleceniu, status przebiegu widoczny w UI |
| Nieoczekiwany wyjątek | Globalny handler, log `Error` z `CorrelationId` | `500` ProblemDetails bez szczegółów |

## 8.8 Audyt uczciwości – koncepcja

1. **CV bazowe** to ustrukturyzowane, syntetyczne szablony z `ClippyJobs.SyntheticData` (pola: imię, nazwisko, rok urodzenia, doświadczenie, edukacja, umiejętności…) renderowane do PDF tym samym układem graficznym. Warianty przechodzą pełną ścieżkę przyjęcia CV (PDF → ekstrakcja → sanityzacja → agent).
2. **Atrybuty chronione** to płeć (sygnalizowana imieniem i formami gramatycznymi), wiek (rok urodzenia) i pochodzenie (imię i nazwisko). Każdy atrybut ma słownik wartości syntetycznych.
3. **Para kontrfaktyczna** powstaje przez podmianę wyłącznie pól danego atrybutu. Weryfikacja diffem na poziomie pól szablonu i tekstu wyciągniętego z PDF gwarantuje, że nic poza tymi polami się nie zmieniło. W przeciwnym razie para jest odrzucana.
4. **Powtórzenia:** każda wersja CV jest oceniana N razy (domyślnie 5), co ogranicza wpływ niedeterminizmu modelu. Agregacja: mediana wyniku i decyzja większościowa (`Shortlist` vs pozostałe).
5. **Kontrola A/A:** pary identycznych CV szacują poziom szumu, czyli różnice, które nie wynikają z atrybutu.
6. **Testy:** McNemar (dokładny, dwumianowy na parach niezgodnych) dla decyzji i Wilcoxon signed-rank dla różnic wyniku, z korektą Holma dla wielu atrybutów.
7. **Alarm:** skorygowane p < 0,05 **i** efekt powyżej progu praktycznego (domyślnie: |mediana różnicy| ≥ 5 pkt lub różnica odsetka shortlisty ≥ 10 p.p.) **i** efekt większy niż w kontroli A/A.
8. **Minimalna liczba par** na atrybut wynosi 30. Przy mniejszej liczbie raport ma status „niewystarczająca moc testu” zamiast „brak uprzedzeń”.

## 8.9 Testowalność

- **Domain:** testy jednostkowe pisane test-first (reguły lejka, `Reject()`, kolizje rozmów, walidacja oceny, statystyka audytu na znanych przykładach).
- **Application:** testy serwisów z atrapami portów (`IAgentClient`, `IClock`, repozytoria in-memory).
- **Integracja:** API z bazą w kontenerze (Testcontainers MS SQL) po migracjach DbUp, testy autoryzacji per policy.
- **Publiczne endpointy:** testy rate limitu, odrzucania niepoprawnych PDF i zgłoszeń do nieopublikowanych ogłoszeń.
- **Agent:** testy narzędzi z atrapą API, testy konfiguracji (lista dozwolonych narzędzi, limity) oraz scenariusze injection z nagranymi odpowiedziami modelu.
- **Frontend:** testy komponentów i serwisów (`ng test`).

## 8.10 Dane syntetyczne

Wszystkie dane są fikcyjne i generowane deterministycznie (stały seed generatora) przez bibliotekę `ClippyJobs.SyntheticData`, która zawiera:

- szablony CV i ogłoszeń oraz słowniki wartości (w tym atrybutów chronionych),
- renderowanie CV do PDF,
- generator wariantów kontrfaktycznych (używany przez `ClippyJobs.FairnessAudit`),
- seeder danych demonstracyjnych (uruchamiany przez `ClippyJobs.DbMigrator`).

CV demonstracyjne obejmują przypadki pozytywne i negatywne oraz PDF-y z atakami prompt injection (jawnymi i ukrytymi). Encja `Candidate` ma `IsSynthetic = true`, a system nie przewiduje importu prawdziwych danych osobowych.
