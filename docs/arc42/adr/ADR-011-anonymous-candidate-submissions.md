# ADR-011: Anonimowe zgłoszenia kandydatów przez publiczny portal

**Status:** Zaakceptowana

## Kontekst
CV wgrywają kandydaci, a nie rekruter. Kandydaci nie mają kont, więc zgłoszenie ma być możliwe bez logowania. Konto i rolę ma wyłącznie rekruter. Publiczny, nieuwierzytelniony endpoint przyjmujący pliki to nowa powierzchnia ataku (spam, złośliwe PDF-y, generowanie kosztów agenta).

## Decyzja
- `ClippyJobsApp` ma publiczne trasy (lista opublikowanych ogłoszeń i formularz zgłoszenia) oraz panel rekrutera za logowaniem. Wszystko w jednej aplikacji Angular.
- Formularz zbiera wyłącznie **plik PDF i adres e-mail**. Kandydat dostaje numer zgłoszenia. Nie ma podglądu statusu ani wysyłki e-maili.
- Publiczne endpointy (`/api/public/*`) są jawnie oznaczone `AllowAnonymous`. Zwracają tylko dane opublikowanych ogłoszeń, a zgłoszenia przyjmują tylko dla ogłoszeń w stanie `Published`. Nie ma endpointu publicznego do odczytu zgłoszeń.
- Ochrona przed nadużyciami: **rate limit per IP** na wysyłanie zgłoszeń, limity pliku PDF (ADR-010) i **brak automatycznego screeningu**. Agenta uruchamia wyłącznie rekruter, więc anonimowy ruch nie generuje kosztów modelu.
- Konto IdP (login i hasło jako GUID-y) należy do rekrutera (rola `Recruiter`). Wszystkie pozostałe endpointy wymagają uwierzytelnienia.

## Konsekwencje
- (+) Realistyczny proces: kandydat aplikuje, rekruter ocenia.
- (+) Koszty agenta pozostają pod kontrolą rekrutera.
- (−) Brak weryfikacji tożsamości kandydata i adresu e-mail. Zgłoszenia mogą być fałszywe, co mitygują rate limit i przegląd rekrutera.
- (−) Rate limit per IP można obejść z wielu adresów. To świadome uproszczenie (brak CAPTCHA).
