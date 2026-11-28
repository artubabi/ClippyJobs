import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, exhaustMap, retry, switchMap, takeWhile, tap, timer } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { jobPostingUrl } from '../../job-postings/job-postings.urls';
import { PIPELINE_URL } from '../../pipeline/pipeline.urls';
import { AssessmentCardComponent } from '../assessment-card/assessment-card.component';
import { ShortlistReviewComponent } from '../shortlist-review/shortlist-review.component';
import { ScreeningApiService } from '../screening-api.service';
import {
  POLL_INTERVAL_MS,
  POLL_RETRIES,
  ScreeningRun,
  isActive,
  progressPercent,
} from '../screening.models';

@Component({
  selector: 'app-screening-run',
  imports: [
    RouterLink,
    TranslocoPipe,
    SheetComponent,
    AssessmentCardComponent,
    ShortlistReviewComponent,
  ],
  templateUrl: './screening-run.component.html',
  styleUrl: './screening-run.component.scss',
})
export class ScreeningRunComponent {
  private readonly api = inject(ScreeningApiService);
  private readonly language = inject(LanguageService);
  protected readonly pipelineUrl = PIPELINE_URL;

  readonly runId = input.required<string>();

  protected readonly run = signal<ScreeningRun | undefined>(undefined);
  protected readonly failed = signal(false);
  private readonly reload = signal(0);

  protected readonly active = computed(() => {
    const run = this.run();
    return run !== undefined && isActive(run.status);
  });
  protected readonly percent = computed(() => {
    const run = this.run();
    return run ? progressPercent(run.assessedCount, run.totalCount) : 0;
  });

  constructor() {
    let shownId: string | undefined;
    toObservable(computed(() => ({ id: this.runId(), reload: this.reload() })))
      .pipe(
        tap(({ id }) => {
          this.failed.set(false);
          if (id !== shownId) {
            shownId = id;
            this.run.set(undefined);
          }
        }),
        switchMap(({ id }) =>
          // Poll until the run reaches a final status. exhaustMap lets a slow answer finish first,
          // and a failed poll is retried a few times before the page gives up and offers a retry.
          timer(0, POLL_INTERVAL_MS).pipe(
            exhaustMap(() =>
              this.api.run(id).pipe(retry({ count: POLL_RETRIES, delay: POLL_INTERVAL_MS })),
            ),
            takeWhile((run) => isActive(run.status), true),
            catchError(() => {
              this.failed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((run) => this.run.set(run));
  }

  protected retry() {
    this.reload.update((value) => value + 1);
  }

  protected postingUrl(run: ScreeningRun) {
    return jobPostingUrl(run.jobPostingId);
  }

  protected date(isoDate: string) {
    return formatDateTime(isoDate, this.language.active());
  }

  protected usd(amount: number) {
    return amount.toFixed(2);
  }
}
