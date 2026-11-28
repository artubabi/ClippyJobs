import {
  EMPTY,
  Observable,
  distinctUntilChanged,
  fromEvent,
  interval,
  map,
  of,
  startWith,
  switchMap,
} from 'rxjs';

/**
 * Ticks at once, then every `periodMs` while the browser tab is visible, and at once when it becomes visible again.
 * A page that starts hidden still ticks once, so it has data when it is shown. Callers pair it with `exhaustMap`,
 * so a slow answer never overlaps the next request.
 */
export function visibleInterval(document: Document, periodMs: number): Observable<unknown> {
  return fromEvent(document, 'visibilitychange').pipe(
    startWith(null),
    map(() => document.visibilityState !== 'hidden'),
    distinctUntilChanged(),
    switchMap((isVisible, index) =>
      isVisible ? interval(periodMs).pipe(startWith(0)) : index === 0 ? of(0) : EMPTY,
    ),
  );
}
