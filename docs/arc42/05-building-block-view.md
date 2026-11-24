# 5. Widok bloków budujących

## 5.1 Poziom 1 – kontenery systemu

```mermaid
flowchart TB
    candidate["👤 Kandydat"]
    recruiter["👤 Rekruter"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA, nginx]<br/>Portal kariery + panel rekrutera"]
        idp["ClippyJobs.IdentityProvider<br/>[ASP.NET Core]<br/>Weryfikacja poświadczeń, JWT RS256, JWKS"]
        api["ClippyJobs.Api<br/>[ASP.NET Core minimal API]<br/>Endpointy publiczne, rekrutera i agenta"]
        core["ClippyJobs.Core.*<br/>[biblioteki .NET]<br/>Domain, Application, Infrastructure"]
        sched["ClippyJobs.Scheduling<br/>[.NET Worker]<br/>Zadania okresowe"]
        audit["ClippyJobs.FairnessAudit<br/>[.NET konsola]<br/>Test kontrfaktyczny"]
        migr["ClippyJobs.DbMigrator<br/>[.NET konsola, DbUp]<br/>Schemat + uruchomienie seedu"]
        synth["ClippyJobs.SyntheticData<br/>[biblioteka .NET]<br/>Szablony CV, słowniki, PDF, seeder"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]<br/>Pętla agenta + narzędzia"]
        db[("MS SQL")]
    end
    anthropic["Anthropic API"]

    candidate --> app
    recruiter --> app
    app --> api
    app --> idp
    api --> core
    sched --> core
    audit --> core
    core --> db
    migr --> db
    migr --> synth
    audit --> synth
    synth --> core
    api --> agent
    agent --> api
    agent --> idp
    agent --> anthropic
```

| Blok | Odpowiedzialność | Rodzaj |
|------|------------------|--------|
| `ClippyJobsApp` | Część publiczna (bez logowania): portal kariery z listą opublikowanych ogłoszeń i formularzem zgłoszenia (PDF + e-mail). Panel rekrutera (za logowaniem): ogłoszenia, kandydaci i CV, lejek (kanban), wyniki screeningu z uzasadnieniami i flagami, shortlista, kalendarz rozmów, raporty audytu uczciwości. | Frontend |
| `ClippyJobs.Api` | Host HTTP: trzy grupy endpointów (`/api/public/*` anonimowe z rate limitem, `/api/*` dla policy `Recruiter`, `/api/agent/*` dla policy `Agent`), mapowanie endpointów (minimal API), uwierzytelnienie JWT, autoryzacja przez policy, walidacja wejścia, ProblemDetails. Deleguje do serwisów `Core.Application`. Brak logiki domenowej. | Host (core) |
| `ClippyJobs.Core.Domain` | Encje (rich entities), value objects, reguły domenowe, zdarzenia domenowe, interfejsy repozytoriów i portów. | Biblioteka (core) |
| `ClippyJobs.Core.Application` | Serwisy przypadków użycia: orkiestracja wywołań encji i portów, transakcje (Unit of Work), mapowanie na DTO. | Biblioteka (core) |
| `ClippyJobs.Core.Infrastructure` | `ClippyJobsDbContext` i mapowania EF Core, implementacje repozytoriów, `HttpAgentClient`, `PdfCvTextExtractor`, `RuleBasedCvSanitizer`, `SystemClock`, rejestracja DI. | Biblioteka (core) |
| `ClippyJobs.IdentityProvider` | Weryfikacja loginu i hasła (porównanie hasha), poświadczenia serwisowe agenta, wydawanie JWT RS256, publikacja JWKS. | Host (nie-core) |
| `ClippyJobs.Scheduling` | Cienki host zadań okresowych. Wywołuje serwisy `Core.Application` (przypomnienia o rozmowach, wygasanie slotów, timeout przebiegów agenta) i nie zawiera własnej logiki domenowej. | Host (nie-core) |
| `ClippyJobs.FairnessAudit` | Generowanie par kontrfaktycznych, zlecanie ocen agentowi, obliczenia statystyczne, zapis raportu. | Konsola (nie-core) |
| `ClippyJobs.DbMigrator` | Uruchomienie skryptów SQL schematu (DbUp), a następnie, gdy `SEED_SYNTHETIC_DATA=true`, seedera z `ClippyJobs.SyntheticData`. | Konsola (nie-core) |
| `ClippyJobs.SyntheticData` | Ustrukturyzowane szablony CV, słowniki atrybutów chronionych, renderowanie CV do PDF, generator wariantów kontrfaktycznych i seeder danych demonstracyjnych. Seeder zapisuje dane przez serwisy `Core.Application`, więc syntetyczne PDF-y przechodzą tę samą ekstrakcję i sanityzację co wgrane przez rekrutera. | Biblioteka (nie-core) |
| `clippyjobs-agent` | Serwer HTTP przyjmujący zlecenia przebiegów, konfiguracja Claude Agent SDK (prompt systemowy, narzędzia, limity), raportowanie wyniku przebiegu do API. | Serwis (nie-core) |

Zależności projektów .NET:

```mermaid
flowchart BT
    domain["Core.Domain"]
    application["Core.Application"]
    infra["Core.Infrastructure"]
    api["Api"]
    sched["Scheduling"]
    audit["FairnessAudit"]
    migr["DbMigrator"]
    idp["IdentityProvider"]
    synth["SyntheticData"]

    application --> domain
    infra --> domain
    infra --> application
    api --> application
    api --> infra
    sched --> application
    sched --> infra
    audit --> application
    audit --> infra
    audit --> synth
    synth --> application
    migr --> synth
    migr --> infra
```

`Core.Domain` nie zależy od niczego, w tym od EF Core. `IdentityProvider` nie zależy od Core. `DbMigrator` korzysta z Core tylko pośrednio, do uruchomienia seedera.

## 5.2 Poziom 2 – ClippyJobs.Core

### 5.2.1 Moduły domenowe

```mermaid
flowchart LR
    subgraph domain["Core.Domain"]
        jobs["Jobs<br/>JobPosting, JobRequirement"]
        cand["Candidates<br/>Candidate, CvDocument"]
        pipe["Pipeline<br/>Application, PipelineStage"]
        scr["Screening<br/>ScreeningRun, Assessment,<br/>RequirementEvidence, ShortlistProposal"]
        intv["Interviews<br/>InterviewSlot, Interview"]
        fair["Fairness<br/>FairnessAuditRun, CounterfactualPair,<br/>FairnessResult"]
        aud["Auditing<br/>AuditLogEntry"]
        ports["Porty<br/>IRepository&lt;T&gt;, IUnitOfWork,<br/>IAgentClient, ICvTextExtractor,<br/>ICvSanitizer, IClock"]
    end
    pipe --> jobs
    pipe --> cand
    scr --> pipe
    intv --> pipe
    fair --> scr
```

| Moduł | Najważniejsze encje i zachowania |
|-------|----------------------------------|
| Jobs | `JobPosting`: `AddRequirement()`, `Publish()`, `Close()` (nie można publikować bez wymagań obowiązkowych ani edytować wymagań zamkniętego ogłoszenia). `JobRequirement`: opis, typ (`Mandatory`/`NiceToHave`), waga. |
| Candidates | `Candidate`: e-mail z formularza, `IsSynthetic` zawsze `true`, `Submit()` tworzy kandydata ze zgłoszenia. `CvDocument`: `OriginalPdf` (plik), `ExtractedText` (tekst widoczny), `SanitizedText`, `InjectionFlags`, `AttachSanitized()`. Plik i treść niezsanityzowana nigdy nie trafiają do agenta. |
| Pipeline | `Application` (kandydat × ogłoszenie): `Stage`, `MoveTo()`, `Shortlist()`, `Reject(actor, reason)`. Pilnuje dozwolonych przejść (patrz [8.1](08-crosscutting-concepts.md#81-model-domeny)). |
| Screening | `ScreeningRun`: `Start()`, `RecordAssessment()`, `Complete(turns, cost)`, `Fail()`, `TimeOut()`, limity i koszt. `Assessment`: wynik 0–100, rekomendacja (`Shortlist`/`Hold`/`NotRecommended`), uzasadnienie, lista `RequirementEvidence` (wymaganie, poziom spełnienia, cytat z CV). `ShortlistProposal`: propozycja agenta, `Accept()`/`Modify()`/`Dismiss()` przez rekrutera. |
| Interviews | `InterviewSlot`: przedział czasu, `Reserve()`/`Release()`, `Expire()`. `Interview`: `Schedule()` (tylko dla aplikacji na shortliście, bez kolizji), `Reschedule()`, `Cancel()`, `Complete()`. |
| Fairness | `FairnessAuditRun`: konfiguracja (ogłoszenie, atrybuty, liczba par, powtórzenia), `RecordOutcome()`, `Conclude()`. `CounterfactualPair`: CV bazowe, wariant, zmieniony atrybut. `FairnessResult`: statystyki i p-wartości per atrybut, flaga alarmu. |
| Auditing | `AuditLogEntry`: aktor (`Candidate`/`Recruiter`/`Agent`/`System`), akcja, encja, uzasadnienie, `CorrelationId`, czas. |

### 5.2.2 Serwisy aplikacyjne (Core.Application)

Serwisy są małe i odpowiadają przypadkom użycia. Przykłady:

| Serwis | Przypadek użycia |
|--------|------------------|
| `JobPostingService` | Tworzenie, edycja wymagań, publikacja, zamknięcie ogłoszenia |
| `CandidateIntakeService` | Przyjęcie zgłoszenia kandydata (portal, seeder, audyt) z CV w PDF: sprawdzenie, czy ogłoszenie jest opublikowane, walidacja pliku, ekstrakcja tekstu (`ICvTextExtractor`), sanityzacja (`ICvSanitizer`), utworzenie `Application` |
| `PublicJobBoardQueryService` | Odczyt opublikowanych ogłoszeń dla portalu kariery (bez danych wewnętrznych) |
| `ScreeningRunService` | Start przebiegu (sprawdzenie limitu dziennego), zlecenie agentowi (`IAgentClient`), obsługa zakończenia |
| `AgentToolService` | Obsługa wywołań narzędzi agenta: odczyt danych w zakresie przebiegu, przyjęcie ocen i propozycji |
| `AssessmentValidator` | Walidacja wyniku agenta (zakres wyniku, istniejące wymagania, cytaty obecne w CV) |
| `ShortlistReviewService` | Akceptacja, modyfikacja i odrzucenie propozycji shortlisty przez rekrutera |
| `PipelineService` | Przesuwanie aplikacji w lejku i odrzucenie (tylko rekruter) |
| `InterviewSchedulingService` | Sloty, umawianie, przekładanie i odwoływanie rozmów |
| `InterviewReminderService` | Wyznaczanie przypomnień (wywoływany przez Scheduling) |
| `FairnessReportQueryService` | Odczyt raportów audytu uczciwości dla UI |

### 5.2.3 Infrastructure

| Element | Odpowiedzialność |
|---------|------------------|
| `ClippyJobsDbContext` + `IEntityTypeConfiguration<T>` | Mapowanie encji Domain na istniejący schemat (tworzony przez DbUp), backing fields dla rich entities |
| Repozytoria (`JobPostingRepository`, `ApplicationRepository`, …) | Implementacje interfejsów z Domain |
| `HttpAgentClient : IAgentClient` | Zlecanie przebiegów do `clippyjobs-agent` (`POST /runs`) z kluczem serwisowym, timeouty, retry |
| `PdfCvTextExtractor : ICvTextExtractor` | Ekstrakcja tekstu z PDF z limitami (rozmiar, strony, czas). Pomija i flaguje treści ukryte: tekst w kolorze tła, mikroskopijny, poza obszarem strony, w warstwach niewidocznych, adnotacjach i metadanych. Odrzuca PDF z JavaScriptem, osadzonymi plikami lub zaszyfrowane. |
| `RuleBasedCvSanitizer : ICvSanitizer` | Normalizacja Unicode, usuwanie znaków niewidocznych i ukrytego tekstu, wykrywanie wzorców poleceń skierowanych do modelu |
| `SystemClock : IClock` | Czas systemowy (podmienialny w testach) |

## 5.3 Poziom 2 – clippyjobs-agent

```mermaid
flowchart LR
    http["HTTP API<br/>POST /runs, GET /health"]
    runner["RunExecutor<br/>konfiguracja ClaudeAgentOptions,<br/>limity, raport wyniku"]
    prompt["Prompt systemowy<br/>reguły oceny, zasada: CV = dane"]
    tools["In-process MCP server<br/>narzędzia ClippyJobs"]
    apiclient["ClippyJobsApiClient<br/>token Agent z IdP"]
    sdk["Claude Agent SDK"]

    http --> runner
    runner --> sdk
    runner --> prompt
    sdk --> tools
    tools --> apiclient
    runner --> apiclient
```

### Narzędzia agenta i ich uprawnienia

Agent ma **wyłącznie** poniższe narzędzia. Wbudowane narzędzia SDK (Bash, Read, Write, Edit, Glob, Grep, WebFetch, WebSearch, Task) są wyłączone, a `allowed_tools` zawiera tylko narzędzia z tej listy. Każde narzędzie działa w kontekście jednego `ScreeningRun`. API odrzuca odwołania do zasobów spoza przebiegu.

| Narzędzie | Endpoint API (policy `Agent`) | Uprawnienie | Opis |
|-----------|-------------------------------|-------------|------|
| `get_job_requirements` | `GET /api/agent/runs/{runId}/job` | odczyt | Tytuł, opis i lista wymagań ogłoszenia z identyfikatorami |
| `list_candidates` | `GET /api/agent/runs/{runId}/applications` | odczyt | Identyfikatory aplikacji objętych przebiegiem |
| `get_candidate_cv` | `GET /api/agent/runs/{runId}/applications/{applicationId}/cv` | odczyt | **Zsanityzowany** tekst CV (pełna treść, zgodnie z założeniem izolowanego środowiska agenta, patrz [2.3](02-architecture-constraints.md#23-założenia)) oraz flagi sanityzacji |
| `submit_assessment` | `POST /api/agent/runs/{runId}/assessments` | zapis propozycji | Wynik 0–100, rekomendacja, uzasadnienie i dowody per wymaganie. Walidowane przez API. |
| `propose_shortlist` | `POST /api/agent/runs/{runId}/shortlist-proposal` | zapis propozycji | Uporządkowana lista aplikacji z uzasadnieniem. Wymaga ocen wszystkich wskazanych aplikacji. |

Agent nie ma narzędzi do: odrzucania kandydatów, zmiany etapu lejka, planowania rozmów, kontaktu z kandydatem, dostępu do Internetu, systemu plików ani powłoki.

Endpoint `POST /api/agent/runs/{runId}/completion` (raport zakończenia: status, liczba kroków, koszt) wywołuje sam `RunExecutor` po zakończeniu pętli SDK. Nie jest on narzędziem dostępnym dla modelu.
