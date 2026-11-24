# ADR-007: Decyzja o odrzuceniu zawsze należy do rekrutera

**Status:** Zaakceptowana

## Kontekst
Odrzucenie kandydata to akcja wysokiego ryzyka z konsekwencjami prawnymi i etycznymi. Agent może się mylić lub zostać zmanipulowany.

## Decyzja
- Agent tylko rekomenduje (`Shortlist`/`Hold`/`NotRecommended`) i proponuje shortlistę.
- `Application.Reject(actor, reason)` w Domain wymaga aktora `Recruiter` i niepustego uzasadnienia.
- Endpoint odrzucenia jest dostępny tylko dla policy `Recruiter`, a agent nie ma narzędzia zmieniającego lejek.
- Każda decyzja jest zapisywana w `AuditLogEntry`.

## Konsekwencje
- (+) Gwarancja na trzech poziomach: narzędzia, autoryzacja, domena.
- (−) Więcej pracy ręcznej rekrutera. To świadomy kompromis na rzecz kontroli.
