# 3. Kontekst i zakres

## 3.1 Kontekst biznesowy

```mermaid
flowchart LR
    candidate["👤 Kandydat<br/>[Osoba, anonimowa]<br/>Przegląda ogłoszenia, wysyła CV"]
    recruiter["👤 Rekruter<br/>[Osoba, konto]<br/>Prowadzi rekrutację, podejmuje decyzje"]
    system["ClippyJobs<br/>[System]<br/>Portal kariery, ogłoszenia, lejek,<br/>screening CV przez agenta, rozmowy, audyt uczciwości"]
    llm["Anthropic API<br/>[System zewnętrzny]<br/>Model językowy Claude Sonnet"]

    candidate -- "CV (PDF) + e-mail – nieufne wejście" --> system
    system -- "opublikowane ogłoszenia, numer zgłoszenia" --> candidate
    recruiter -- "zarządza ogłoszeniami, zleca screening,<br/>zatwierdza shortlistę, odrzuca, umawia rozmowy" --> system
    system -- "rekomendacje, uzasadnienia, flagi,<br/>raporty uczciwości, przypomnienia" --> recruiter
    system -- "prompty z CV zsanityzowanymi" --> llm
    llm -- "odpowiedzi modelu, wywołania narzędzi" --> system
```

| Partner | Wejście do systemu | Wyjście z systemu |
|---------|--------------------|-------------------|
| Kandydat (anonimowy, bez konta) | CV w PDF i adres e-mail przesłane formularzem do opublikowanego ogłoszenia | Lista opublikowanych ogłoszeń, numer zgłoszenia |
| Rekruter (konto, rola `Recruiter`) | Ogłoszenia, zlecenie screeningu, decyzje (zatwierdzenie shortlisty, przesunięcie w lejku, odrzucenie), sloty i rozmowy | Lejek, oryginalne CV i e-mail kandydata, oceny i uzasadnienia agenta, flagi CV, raporty audytu uczciwości, przypomnienia o rozmowach |
| Anthropic API | Odpowiedzi modelu (tekst, wywołania narzędzi), zużycie tokenów | Prompt systemowy, wymagania ogłoszenia, **zsanityzowane** CV w bloku danych |

Wszyscy kandydaci i CV są **syntetyczni**: generowani przez `ClippyJobs.SyntheticData` albo wysyłani przez portal z syntetycznymi plikami.

Poza zakresem:
- Konta kandydatów, podgląd statusu zgłoszenia, kontakt z kandydatem z systemu (e-mail, SMS). Rekruter kontaktuje się z kandydatem poza systemem.
- Integracje z zewnętrznymi kalendarzami i systemami ATS/HR.
- Prawdziwe dane osobowe.
- Wielu rekruterów i role inne niż `Recruiter` (oraz techniczna rola `Agent`).

## 3.2 Kontekst techniczny

```mermaid
flowchart LR
    cbrowser["Przeglądarka<br/>[Kandydat]"]
    rbrowser["Przeglądarka<br/>[Rekruter]"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA + nginx]<br/>trasy publiczne + panel rekrutera"]
        idp["ClippyJobs.IdentityProvider"]
        api["ClippyJobs.Api"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]<br/>środowisko izolowane"]
        db[("MS SQL")]
    end
    anthropic["Anthropic API<br/>[zewnętrzny]"]

    cbrowser -- "HTTPS" --> app
    rbrowser -- "HTTPS" --> app
    app -- "HTTP /api/public/* (anonimowo, rate limit)" --> api
    app -- "HTTP /api/* (Bearer JWT)" --> api
    app -- "HTTP /idp/*: token" --> idp
    api -- "HTTP: JWKS" --> idp
    api -- "HTTP: POST /runs" --> agent
    agent -- "HTTP /api/agent/*, Bearer JWT (rola Agent)" --> api
    agent -- "HTTP: client credentials" --> idp
    agent -- "HTTPS: Messages API" --> anthropic
    api -- "TDS (EF Core)" --> db
```

| Kanał | Protokół | Opis |
|-------|----------|------|
| Przeglądarka → ClippyJobsApp | HTTP(S) | Statyczna SPA. nginx proxuje `/api/` do API i `/idp/` do IdP, więc przeglądarka komunikuje się z jednym originem. |
| SPA (kandydat) → API | HTTP, JSON / multipart | Endpointy `/api/public/*` bez uwierzytelnienia: lista opublikowanych ogłoszeń i wysłanie zgłoszenia (PDF + e-mail). Rate limit per IP. |
| SPA (rekruter) → IdP | HTTP, JSON | `POST /connect/token` z loginem i hasłem, w odpowiedzi JWT (RS256). |
| SPA (rekruter) → API | HTTP, JSON, `Authorization: Bearer` | Endpointy rekrutera chronione policy `Recruiter`. |
| API → IdP | HTTP | Pobranie kluczy publicznych (`/.well-known/jwks.json`) do weryfikacji podpisu tokenów. |
| API → clippyjobs-agent | HTTP, JSON | Zlecenie przebiegu (`POST /runs`). Sieć wewnętrzna, uwierzytelnienie wspólnym kluczem serwisowym. |
| clippyjobs-agent → API | HTTP, JSON, `Authorization: Bearer` | Narzędzia agenta wywołują wąskie endpointy `/api/agent/*` chronione policy `Agent`. |
| clippyjobs-agent → Anthropic API | HTTPS | Jedyny ruch wychodzący do Internetu. Klucz API tylko w kontenerze agenta. |
| API / hosty .NET → MS SQL | TDS | EF Core przez repozytoria. Migrator DbUp tworzy schemat. |
