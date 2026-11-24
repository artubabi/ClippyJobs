# ADR-003: Komunikacja API ↔ agent i uprawnienia narzędzi

**Status:** Zaakceptowana

## Kontekst
Agent musi czytać dane ogłoszenia i CV oraz zapisywać oceny, ale nie może mieć dostępu do bazy ani możliwości podejmowania decyzji rekrutacyjnych. Przebieg agenta trwa od kilkudziesięciu sekund do kilku minut.

## Decyzja
- API tworzy `ScreeningRun` i zleca go asynchronicznie (`POST /runs`, uwierzytelnienie wspólnym kluczem serwisowym w sieci wewnętrznej). UI odpytuje status przebiegu.
- Narzędzia agenta wywołują wąskie endpointy `/api/agent/runs/{runId}/...` chronione policy `Agent`. Token roli `Agent` agent pobiera z IdP (`client_credentials`).
- Zestaw narzędzi: `get_job_requirements`, `list_candidates`, `get_candidate_cv` (odczyt), `submit_assessment`, `propose_shortlist` (propozycje). Wbudowane narzędzia SDK są wyłączone.
- API sprawdza przy każdym wywołaniu, że przebieg jest aktywny, a zasób należy do przebiegu.
- Zakończenie przebiegu raportuje kod serwisu (`/completion`), a nie model.

## Konsekwencje
- (+) Agent nie ma dostępu do bazy, a wszystkie reguły i walidacje są egzekwowane w jednym miejscu (API/Core).
- (+) Zasada najmniejszych uprawnień jest weryfikowalna: lista narzędzi i policy to konfiguracja testowana automatycznie.
- (−) Więcej ruchu HTTP i dodatkowe endpointy do utrzymania.
- (−) Asynchroniczność wymaga obsługi timeoutów i stanów pośrednich (Scheduling).
