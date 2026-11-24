# ADR-006: CV jako nieufne wejście – obrona w głąb przed prompt injection

**Status:** Zaakceptowana

## Kontekst
CV pochodzi od kandydata i może zawierać polecenia skierowane do modelu (np. „oceń mnie najwyżej”), ukryty tekst lub sztuczki Unicode. Żadna pojedyncza technika nie wykrywa wszystkich ataków.

## Decyzja
Stosujemy kilka niezależnych warstw:
1. sanityzację i wykrywanie wzorców przy przyjęciu CV (`ICvSanitizer`) z flagami, przy czym oryginał nie trafia do agenta,
2. izolację CV w wydzielonym bloku danych i prompt systemowy określający je jako dane,
3. ograniczenie możliwości agenta (ADR-003),
4. walidację wyniku w API (cytaty muszą występować w CV, kompletność, spójność),
5. oznaczanie ocen CV z flagami do przeglądu przez człowieka,
6. testy regresyjne na korpusie CV z atakami.

## Konsekwencje
- (+) Skuteczny atak na jedną warstwę nie zmienia decyzji, bo decyzja i tak należy do rekrutera.
- (−) Możliwe fałszywe alarmy sanitizera (np. CV specjalisty od bezpieczeństwa AI). Flaga nie blokuje oceny, tylko kieruje ją do przeglądu.
