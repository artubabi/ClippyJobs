import { DOCUMENT } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, exhaustMap, retry, switchMap, takeWhile, tap } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { ApiError } from '../../../../core/http/api-error';
import { LanguageService } from '../../../../core/i18n/language.service';
import { visibleInterval } from '../../../../core/refresh/visible-interval';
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

const INTERRUPTED_ERROR = 'interrupted';
const NOT_RUNNING = 'fairness_audit.not_running';

@Component({
  selector: 'app-fairness-detail',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './fairness-detail.component.html',
  styleUrl: './fairness-detail.component.scss',
})
export class FairnessDetailComponent {
  private readonly api = inject(FairnessApiService);
  private readonly language = inject(LanguageService);
  private readonly document = inject(DOCUMENT);

  readonly auditId = input.required<string>();

  protected readonly listUrl = FAIRNESS_URL;
  protected readonly audit = signal<FairnessAudit | undefined>(undefined);
  protected readonly failed = signal(false);
  protected readonly cancelling = signal(false);
  protected readonly cancelFailed = signal(false);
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
          // A running audit is polled until it ends, paused while the tab is hidden; a failed poll is retried a few times first.
          visibleInterval(this.document, POLL_INTERVAL_MS).pipe(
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

  protected cancel(auditId: string) {
    this.cancelling.set(true);
    this.cancelFailed.set(false);
    this.api.cancel(auditId).subscribe({
      next: () => this.retry(),
      error: (error: unknown) => {
        this.cancelling.set(false);
        // The audit ended between the last poll and the click: show how it ended instead of an error.
        if (error instanceof ApiError && error.code === NOT_RUNNING) {
          this.retry();
        } else {
          this.cancelFailed.set(true);
        }
      },
    });
  }

  protected progressPercent(audit: FairnessAudit) {
    const { assessmentsDone, assessmentsPlanned } = audit.progress;
    return assessmentsPlanned === 0 ? 0 : Math.round((assessmentsDone / assessmentsPlanned) * 100);
  }

  /** Errors the API stores as a code are translated, older free-text errors are shown as they are. */
  protected errorKey(error: string) {
    return error === INTERRUPTED_ERROR ? 'fairness.detail.interrupted' : null;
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
