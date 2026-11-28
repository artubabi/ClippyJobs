import { DOCUMENT } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import {
  EMPTY,
  Subject,
  catchError,
  distinctUntilChanged,
  exhaustMap,
  fromEvent,
  interval,
  map,
  merge,
  of,
  startWith,
  switchMap,
} from 'rxjs';
import { formatDateTime } from '../../../core/i18n/format-date';
import { LanguageService } from '../../../core/i18n/language.service';
import { SheetComponent } from '../../../shared/sheet/sheet.component';
import { fairnessAuditUrl, FAIRNESS_URL } from '../fairness/fairness.urls';
import { JOB_POSTINGS_URL } from '../job-postings/job-postings.urls';
import { PIPELINE_URL } from '../pipeline/pipeline.urls';
import { SCREENING_URL, screeningRunUrl } from '../screening/screening.urls';
import { AgentStatusChipComponent } from './agent-status-chip/agent-status-chip.component';
import { DashboardApiService } from './dashboard-api.service';
import {
  Dashboard,
  REFRESH_INTERVAL_MS,
  attentionCount,
  budgetPercent,
  hasRoomForRun,
} from './dashboard.models';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, TranslocoPipe, SheetComponent, AgentStatusChipComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent {
  private readonly api = inject(DashboardApiService);
  private readonly language = inject(LanguageService);
  private readonly document = inject(DOCUMENT);
  private readonly reload = new Subject<void>();

  protected readonly pipelineUrl = PIPELINE_URL;
  protected readonly screeningUrl = SCREENING_URL;
  protected readonly postingsUrl = JOB_POSTINGS_URL;
  protected readonly fairnessUrl = FAIRNESS_URL;

  protected readonly dashboard = signal<Dashboard | undefined>(undefined);
  protected readonly failed = signal(false);
  protected readonly updatedAt = signal<Date | undefined>(undefined);

  protected readonly attention = computed(() => {
    const dashboard = this.dashboard();
    return dashboard ? attentionCount(dashboard) : 0;
  });

  constructor() {
    const visible = fromEvent(this.document, 'visibilitychange').pipe(
      startWith(null),
      map(() => this.document.visibilityState !== 'hidden'),
      distinctUntilChanged(),
    );

    // Loads once on entry, then every 30 seconds while the tab is visible, and at once when it becomes visible again.
    merge(
      visible.pipe(
        switchMap((isVisible, index) =>
          isVisible
            ? interval(REFRESH_INTERVAL_MS).pipe(startWith(0))
            : index === 0
              ? of(0)
              : EMPTY,
        ),
      ),
      this.reload,
    )
      .pipe(
        exhaustMap(() =>
          this.api.get().pipe(
            catchError(() => {
              // A failed refresh keeps the last data and only shows a hint.
              this.failed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((dashboard) => {
        this.dashboard.set(dashboard);
        this.failed.set(false);
        this.updatedAt.set(new Date());
      });
  }

  protected retry() {
    this.reload.next();
  }

  protected runUrl(runId: string) {
    return screeningRunUrl(runId);
  }

  protected auditUrl(auditId: string) {
    return fairnessAuditUrl(auditId);
  }

  protected date(isoDate: string | null) {
    return isoDate ? formatDateTime(isoDate, this.language.active()) : '';
  }

  protected time(date: Date) {
    return new Intl.DateTimeFormat(this.language.active(), { timeStyle: 'short' }).format(date);
  }

  protected usd(amount: number) {
    return amount.toFixed(2);
  }

  protected budgetPercent(dashboard: Dashboard) {
    return budgetPercent(dashboard.budget);
  }

  protected roomForRun(dashboard: Dashboard) {
    return hasRoomForRun(dashboard.budget);
  }

  protected total(stages: { count: number }[]) {
    return stages.reduce((sum, stage) => sum + stage.count, 0);
  }
}
