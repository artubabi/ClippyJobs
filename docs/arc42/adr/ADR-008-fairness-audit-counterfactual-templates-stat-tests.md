# ADR-008: Audyt uczciwości – kontrfakty z szablonów i testy statystyczne

**Status:** Zaakceptowana

## Kontekst
Trzeba wiarygodnie sprawdzić, czy decyzje agenta zależą od cech chronionych. Test musi być powtarzalny, odporny na niedeterminizm modelu i odróżniać efekt od szumu. Rozważano też generowanie wariantów przez LLM, ale takie warianty mogą zmieniać więcej niż badany atrybut.

## Decyzja
- `ClippyJobs.FairnessAudit` to osobna aplikacja konsolowa korzystająca z Core.
- Pary kontrfaktyczne powstają deterministycznie z ustrukturyzowanych szablonów CV (`ClippyJobs.SyntheticData`) przez podmianę wyłącznie pól atrybutu chronionego ze słownika. Obie wersje są renderowane do PDF i przechodzą pełną ścieżkę przyjęcia CV. Weryfikacja diffem odbywa się na szablonie i na tekście wyciągniętym z PDF.
- Każda wersja CV jest oceniana N razy. Kontrola A/A mierzy szum.
- Testy: McNemar (dokładny) dla decyzji o shortliście, Wilcoxon signed-rank dla wyniku, korekta Holma. Alarm wymaga istotności statystycznej, progu efektu praktycznego i przewagi nad szumem A/A.
- Przy zbyt małej liczbie par raport zgłasza niewystarczającą moc testu.

## Konsekwencje
- (+) Powtarzalność (stały seed), izolacja badanej zmiennej, interpretowalny wynik.
- (−) Szablonowe CV są mniej naturalne niż rzeczywiste, więc wynik dotyczy zachowania agenta na danych syntetycznych.
- (−) Koszt: liczba ocen = pary × 2 × N (+ A/A), co jest ograniczone budżetem audytu.
