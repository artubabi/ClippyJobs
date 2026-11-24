# ADR-006: CV jako nieufne wejście – obrona w głąb przed prompt injection

**Status:** Zaakceptowana

## Kontekst
CV (PDF) pochodzi od kandydata i może zawierać polecenia skierowane do modelu (np. „oceń mnie najwyżej”), tekst ukryty w PDF (biały, mikroskopijny, poza stroną, w metadanych), sztuczki Unicode lub złośliwą strukturę pliku. Żadna pojedyncza technika nie wykrywa wszystkich ataków.

## Decyzja
Stosujemy kilka niezależnych warstw:
1. bezpieczną ekstrakcję z PDF (`ICvTextExtractor`): limity, odrzucanie aktywnej treści, tylko tekst widoczny, treści ukryte flagowane,
2. sanityzację i wykrywanie wzorców (`ICvSanitizer`) z flagami, przy czym oryginał nie trafia do agenta,
3. izolację CV w wydzielonym bloku danych i prompt systemowy określający je jako dane,
4. ograniczenie możliwości agenta (ADR-003),
5. walidację wyniku w API (cytaty muszą występować w CV, kompletność, spójność),
6. oznaczanie ocen CV z flagami do przeglądu przez człowieka,
7. testy regresyjne na korpusie PDF-ów z atakami.

## Konsekwencje
- (+) Skuteczny atak na jedną warstwę nie zmienia decyzji, bo decyzja i tak należy do rekrutera.
- (−) Możliwe fałszywe alarmy sanitizera (np. CV specjalisty od bezpieczeństwa AI). Flaga nie blokuje oceny, tylko kieruje ją do przeglądu.
