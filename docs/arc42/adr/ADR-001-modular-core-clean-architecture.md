# ADR-001: Modularny Core w warstwach Domain / Application / Infrastructure

**Status:** Zaakceptowana

## Kontekst
System ma wyraźną logikę domenową (lejek, reguły odrzucania, kolizje rozmów, walidacja ocen), którą trzeba testować test-first i chronić przed wpływem infrastruktury. Część funkcjonalności (IdP, migracje, audyt uczciwości, zadania okresowe, agent) ma inny cykl życia i sposób uruchamiania niż API.

## Decyzja
- Core dzielimy na `ClippyJobs.Core.Domain` (rich entities, value objects, interfejsy repozytoriów i portów), `ClippyJobs.Core.Application` (małe serwisy przypadków użycia) i `ClippyJobs.Core.Infrastructure` (EF Core, repozytoria, klienci HTTP).
- Zależności skierowane są do Domain (odwracanie zależności). Domain nie zależy od żadnego frameworka.
- Funkcjonalności nie-core są osobnymi projektami: `ClippyJobs.IdentityProvider`, `ClippyJobs.DbMigrator`, `ClippyJobs.FairnessAudit`, `ClippyJobs.Scheduling`, `ClippyJobs.SyntheticData` (biblioteka), `clippyjobs-agent`. Hosty (`Api`, `Scheduling`, `FairnessAudit`) są cienkie i wywołują `Core.Application`.

## Konsekwencje
- (+) Logika domenowa jest testowalna bez bazy i HTTP. Łatwo podmienić infrastrukturę.
- (+) Moduły nie-core można rozwijać i wdrażać niezależnie.
- (−) Więcej projektów i mapowań (encje ↔ DTO).
- (−) Rich entities wymagają starannej konfiguracji EF (backing fields, prywatne konstruktory).
