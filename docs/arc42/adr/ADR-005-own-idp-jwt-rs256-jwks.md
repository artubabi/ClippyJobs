# ADR-005: Własny uproszczony IdP, JWT RS256 i JWKS

**Status:** Zaakceptowana

## Kontekst
Aplikacja ma jedno konto użytkownika, rekrutera (login i hasło jako GUID-y w sekretach). Kandydaci nie mają kont oraz potrzebuje tożsamości serwisowej dla agenta. Wymaganie: osobny projekt IdP, który waliduje poświadczenia i wystawia token, a API waliduje token przez policy przypisane do endpointów.

## Decyzja
- `ClippyJobs.IdentityProvider` przechowuje w sekretach login i hash PBKDF2 hasła rekrutera oraz identyfikator i hash sekretu klienta agenta.
- `POST /connect/token` obsługuje `password` (rola `Recruiter`) i `client_credentials` (rola `Agent`). Tokeny to JWT podpisane RS256.
- IdP publikuje klucz publiczny pod `/.well-known/jwks.json`. API weryfikuje tokeny przez `AddJwtBearer` i nie zna klucza prywatnego.
- Endpointy API mają jawne `RequireAuthorization("Recruiter" | "Agent")`.

## Konsekwencje
- (+) API nie może wystawiać tokenów. Rotacja klucza jest możliwa przez `kid`.
- (+) Rozdzielone role człowieka i agenta wspierają human-in-the-loop.
- (−) Własny IdP nie jest rozwiązaniem produkcyjnym (brak MFA, odświeżania tokenów, zarządzania użytkownikami). To świadome uproszczenie.
