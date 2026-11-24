# ADR-002: Agent jako osobny serwis Python na Claude Agent SDK

**Status:** Zaakceptowana

## Kontekst
Wymaganie projektu: agent zbudowany na Agent SDK z własnymi narzędziami, a nie pojedyncze wywołanie modelu. Claude Agent SDK jest dostępny dla Pythona i TypeScriptu, ale nie dla .NET. Rozważane opcje to serwis TypeScript, serwis Python, własna pętla w .NET (Anthropic C# SDK) oraz Microsoft Agent Framework.

## Decyzja
Agent jest osobnym serwisem `clippyjobs-agent` w Pythonie, korzystającym z `claude-agent-sdk`. Narzędzia ClippyJobs są zdefiniowane jako in-process MCP server (`create_sdk_mcp_server`), a pętlą agenta, limitami (`max_turns`, `max_budget_usd`) i listą dozwolonych narzędzi zarządza SDK. Serwis udostępnia mały interfejs HTTP do zlecania przebiegów.

## Konsekwencje
- (+) Gotowa, sprawdzona pętla agenta, obsługa narzędzi, limity kosztów i kroków.
- (+) Izolacja: klucz API modelu i ruch do Internetu tylko w jednym kontenerze.
- (−) Trzeci stos technologiczny (Python) obok .NET i Angulara: osobny lint, typecheck i testy w CI.
- (−) Komunikacja sieciowa między API a agentem wymaga uwierzytelnienia w obu kierunkach (patrz ADR-003).
