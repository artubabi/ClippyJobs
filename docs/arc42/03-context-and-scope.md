# 3. Kontekst i zakres

## 3.1 Kontekst biznesowy

```mermaid
flowchart LR
    recruiter["👤 Rekruter<br/>[Osoba]<br/>Prowadzi rekrutację, podejmuje decyzje"]
    system["ClippyJobs<br/>[System]<br/>Ogłoszenia, lejek, screening CV przez agenta,<br/>rozmowy, audyt uczciwości"]
    llm["Anthropic API<br/>[System zewnętrzny]<br/>Model językowy Claude"]
    data["Syntetyczne CV i ogłoszenia<br/>[Dane wejściowe – nieufne]"]

    recruiter -- "zarządza ogłoszeniami, kandydatami,<br/>zatwierdza shortlistę, odrzuca, umawia rozmowy" --> system
    system -- "rekomendacje, uzasadnienia,<br/>raporty uczciwości, przypomnienia" --> recruiter
    data -- "CV (tekst), dane kandydatów" --> system
    system -- "prompty z danymi zsanityzowanymi" --> llm
    llm -- "odpowiedzi modelu, wywołania narzędzi" --> system
```

| Partner | Wejście do systemu | Wyjście z systemu |
|---------|--------------------|-------------------|
| Rekruter | Ogłoszenia, kandydaci, CV, decyzje (zatwierdzenie shortlisty, przesunięcie w lejku, odrzucenie), sloty i rozmowy, uruchomienie screeningu | Lejek, oceny i uzasadnienia agenta, flagi bezpieczeństwa CV, raporty audytu uczciwości, przypomnienia o rozmowach |
| Dane syntetyczne | CV (tekst/Markdown) i dane kandydatów, generowane przez skrypty seed lub wprowadzone ręcznie | – |
| Anthropic API | Odpowiedzi modelu (tekst, wywołania narzędzi), zużycie tokenów | Prompt systemowy, wymagania ogłoszenia, **zsanityzowane** CV w bloku danych |

Poza zakresem:
- Portal kandydata i kontakt z kandydatem (e-mail, SMS).
- Integracje z zewnętrznymi kalendarzami i systemami ATS/HR.
- Prawdziwe dane osobowe.
- Wielu użytkowników i role inne niż rekruter.

## 3.2 Kontekst techniczny

```mermaid
flowchart LR
    browser["Przeglądarka<br/>[Rekruter]"]
    subgraph cj["ClippyJobs"]
        app["ClippyJobsApp<br/>[Angular SPA + nginx]"]
        idp["ClippyJobs.IdentityProvider"]
        api["ClippyJobs.Api"]
        agent["clippyjobs-agent<br/>[Python, Claude Agent SDK]"]
        db[("MS SQL")]
    end
    anthropic["Anthropic API<br/>[zewnętrzny]"]

    browser -- "HTTPS" --> app
    app -- "HTTP /api/* (proxy nginx), Bearer JWT" --> api
    app -- "HTTP /idp/* (proxy nginx): token" --> idp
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
| SPA → IdP | HTTP, JSON | `POST /connect/token` z loginem i hasłem, w odpowiedzi JWT (RS256). |
| SPA → API | HTTP, JSON, `Authorization: Bearer` | Endpointy rekrutera chronione policy `Recruiter`. |
| API → IdP | HTTP | Pobranie kluczy publicznych (`/.well-known/jwks.json`) do weryfikacji podpisu tokenów. |
| API → clippyjobs-agent | HTTP, JSON | Zlecenie przebiegu (`POST /runs`). Sieć wewnętrzna, uwierzytelnienie wspólnym kluczem serwisowym. |
| clippyjobs-agent → API | HTTP, JSON, `Authorization: Bearer` | Narzędzia agenta wywołują wąskie endpointy `/api/agent/*` chronione policy `Agent`. |
| clippyjobs-agent → Anthropic API | HTTPS | Jedyny ruch wychodzący do Internetu. Klucz API tylko w kontenerze agenta. |
| API / hosty .NET → MS SQL | TDS | EF Core przez repozytoria. Migrator DbUp tworzy schemat. |
