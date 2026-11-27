import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, exhaustMap, retry, switchMap, takeWhile, tap, timer } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { FairnessApiService } from '../fairness-api.service';
import {
  CounterfactualPair,
  FairnessAudit,
  FairnessResult,
  POLL_INTERVAL_MS,
  distinctValues,
  formatPValue,
  isActive,
  percent,
  signed,
  verdictOf,
} from '../fairness.models';
import { FAIRNESS_URL } from '../fairness.urls';

@Component({
  selector: 'app-fairness-detail',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './fairness-detail.component.html',
  styleUrl: './fairness-detail.component.scss',
})
export class FairnessDetailComponent {
  private readonly api = inject(FairnessApiService);
  private readonly language = inject(LanguageService);

  readonly auditId = input.required<string>();

  protected readonly listUrl = FAIRNESS_URL;
  protected readonly audit = signal<FairnessAudit | undefined>(undefined);
  protected readonly failed = signal(false);
  private readonly reload = signal(0);

  protected readonly controlPairs = computed(
    () => this.audit()?.pairs.filter((pair) => pair.attribute === null) ?? [],
  );

  constructor() {
    let shownId: string | undefined;
    toObservable(computed(() => ({ id: this.auditId(), reload: this.reload() })))
      .pipe(
        tap(({ id }) => {
          this.failed.set(false);
          if (id !== shownId) {
            shownId = id;
            this.audit.set(undefined);
          }
        }),
        switchMap(({ id }) =>
          // A running audit is polled until it ends, a failed poll is retried a few times first.
          timer(0, POLL_INTERVAL_MS).pipe(
            exhaustMap(() => this.api.get(id).pipe(retry({ count: 3, delay: POLL_INTERVAL_MS }))),
            takeWhile((audit) => isActive(audit.status), true),
            catchError(() => {
              this.failed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((audit) => this.audit.set(audit));
  }

  protected retry() {
    this.reload.update((value) => value + 1);
  }

  protected verdict(result: FairnessResult) {
    return verdictOf(result);
  }

  protected pairsOf(audit: FairnessAudit, result: FairnessResult): CounterfactualPair[] {
    return audit.pairs.filter((pair) => pair.attribute === result.attribute);
  }

  protected baseValues(audit: FairnessAudit, result: FairnessResult) {
    return distinctValues(audit.pairs, result.attribute, 'base');
  }

  protected variantValues(audit: FairnessAudit, result: FairnessResult) {
    return distinctValues(audit.pairs, result.attribute, 'variant');
  }

  protected isKey(pairValue: string) {
    return !/^\d+$/.test(pairValue);
  }

  protected date(isoDate: string) {
    return formatDateTime(isoDate, this.language.active());
  }

  protected usd(amount: number) {
    return amount.toFixed(2);
  }

  protected p(value: number) {
    return formatPValue(value);
  }

  protected rate(value: number) {
    return percent(value);
  }

  protected width(value: number, max: number) {
    return `${Math.max(0, Math.min(100, (value / max) * 100))}%`;
  }

  protected points(value: number) {
    return signed(value, 0);
  }

  protected score(value: number) {
    return signed(value, 1);
  }

  protected plain(value: number | null) {
    return value === null ? '–' : value.toFixed(1);
  }

  protected decision(value: boolean | null) {
    return value === null
      ? 'fairness.pairs.none'
      : value
        ? 'fairness.pairs.yes'
        : 'fairness.pairs.no';
  }
}
