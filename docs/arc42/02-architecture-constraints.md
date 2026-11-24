# 2. Ograniczenia architektoniczne

## 2.1 Ograniczenia techniczne

| Ograniczenie | Opis |
|--------------|------|
| Backend .NET 10 | API jako ASP.NET Core **minimal API**. Rozwiązanie w formacie `.slnx`. |
| Frontend Angular | SPA w Angularze (routing, SCSS, bez SSR), serwowana przez nginx, który proxuje `/api/` do API. |
| Baza danych MS SQL | MS SQL Server uruchamiany jako kontener. |
| ORM: Entity Framework Core | Encje z warstwy Domain są mapowane na tabele przez EF Core (konfiguracja Fluent API w Infrastructure). |
| Migracje: DbUp | Schemat bazy powstaje wyłącznie ze skryptów SQL uruchamianych przez DbUp w osobnej aplikacji konsolowej. **EF Core Migrations nie są używane.** |
| CV w formacie PDF | CV przyjmowane jako pliki PDF (limit rozmiaru i liczby stron), tekst wyciągany po stronie serwera. |
| Agent: Claude Agent SDK | Agent zbudowany na Claude Agent SDK (Python) z własnymi narzędziami, a nie pojedyncze wywołanie modelu. Model: Claude Sonnet. |
| Logowanie: Serilog | Logi trafiają na konsolę i do pliku rotowanego codziennie, z retencją 30 dni. |
| Uwierzytelnianie | Własny, uproszczony IdP. Jedno konto rekrutera (login i hasło jako GUID-y w sekretach), tokeny JWT. Kandydaci korzystają z portalu bez logowania. |
| Konteneryzacja | Całość uruchamiana przez `docker compose`. |

## 2.2 Ograniczenia organizacyjne

| Ograniczenie | Opis |
|--------------|------|
| Dane syntetyczne | Wyłącznie dane syntetyczne lub publiczne. Żadnych prawdziwych danych osobowych ani danych klientów. |
| Brak sekretów w repozytorium | Konfiguracja wrażliwa (hasła, klucze, klucz API modelu) wyłącznie przez zmienne środowiskowe lub user-secrets. |
| Praca przez pull requesty | Gałęzie `feature/<nazwa>`, PR do gałęzi `test`, przegląd kodu widoczny w PR. |
| CI | Każdy PR uruchamia lint, typecheck i testy (.NET, Angular, Python). |
| Test-first | Logika domenowa powstaje w podejściu test-first. |
| Dokumentacja | arc42 (ta dokumentacja), krótkie ADR, model zagrożeń, README z instrukcją uruchomienia od zera. |

## 2.3 Założenia

| Założenie | Opis |
|-----------|------|
| Izolowane środowisko agenta | Agent działa w izolowanym środowisku (osobny kontener w sieci wewnętrznej, ruch wychodzący wyłącznie do Anthropic API, brak narzędzi sieciowych, plikowych i powłoki). Przy tym założeniu agent może przetwarzać **pełne** (zsanityzowane) CV, łącznie z danymi osobowymi. Dane są syntetyczne. |
| Kandydaci anonimowi | Kandydaci nie mają kont. Tożsamości i adresu e-mail kandydata system nie weryfikuje. |

## 2.4 Konwencje

| Konwencja | Opis |
|-----------|------|
| Podział Core | `ClippyJobs.Core.Domain`, `ClippyJobs.Core.Application`, `ClippyJobs.Core.Infrastructure` (szczegóły w [sekcji 5](05-building-block-view.md)). |
| Funkcjonalności nie-core | Wydzielone do osobnych projektów (IdP, migrator, audyt uczciwości, scheduling, dane syntetyczne, serwis agenta). |
| Rich entities | Encje zawierają zachowania i strzegą swoich niezmienników. Brak publicznych setterów zmieniających stan z pominięciem reguł. |
| Odwracanie zależności | Interfejsy (repozytoria, porty) w Domain, implementacje w Application/Infrastructure. |
| Repository pattern | Dostęp do danych wyłącznie przez interfejsy repozytoriów. |
| Małe serwisy, SOLID | Brak „UberService” i „UberEntity”. Jeden serwis to jeden przypadek użycia lub spójna grupa. |
| Styl C# | Primary constructors, nullable reference types włączone. |
| Język | Kod i nazwy techniczne po angielsku, dokumentacja po polsku. |
