import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, finalize, forkJoin, switchMap, tap } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { AgentStatusChipComponent } from '../../dashboard/agent-status-chip/agent-status-chip.component';
import { DashboardApiService } from '../../dashboard/dashboard-api.service';
import { AgentStatus, canScreen } from '../../dashboard/dashboard.models';
import { ScreeningApiService } from '../screening-api.service';
import {
  EligibleCount,
  ScreeningRunSummary,
  isActive,
  maxStartCount,
  progressPercent,
} from '../screening.models';
import { screeningRunUrl } from '../screening.urls';

@Component({
  selector: 'app-screening-panel',
  imports: [ReactiveFormsModule, RouterLink, TranslocoPipe, AgentStatusChipComponent],
  templateUrl: './screening-panel.component.html',
  styleUrl: './screening-panel.component.scss',
})
export class ScreeningPanelComponent {
  private readonly api = inject(ScreeningApiService);
  private readonly dashboardApi = inject(DashboardApiService);
  private readonly router = inject(Router);
  private readonly language = inject(LanguageService);

  readonly postingId = input.required<string>();

  protected readonly count = new FormControl<number | null>(null);
  protected readonly eligible = signal<EligibleCount | undefined>(undefined);
  protected readonly history = signal<ScreeningRunSummary[] | undefined>(undefined);
  protected readonly loadFailed = signal(false);
  protected readonly busy = signal(false);
  /** Undefined while unknown: then Start stays enabled and a refused start is reported by the error interceptor. */
  protected readonly agentStatus = signal<AgentStatus | undefined>(undefined);
  protected readonly agentBlocked = computed(() => {
    const status = this.agentStatus();
    return status !== undefined && !canScreen(status);
  });
  protected readonly submitted = signal(false);
  private readonly countValue = signal<number | null>(null);
  private readonly reload = signal(0);

  protected readonly max = computed(() => {
    const eligible = this.eligible();
    return eligible ? maxStartCount(eligible) : 0;
  });
  protected readonly countValid = computed(() => {
    const value = this.countValue();
    return Number.isInteger(value) && value! >= 1 && value! <= this.max();
  });
  protected readonly showCountError = computed(() => this.submitted() && !this.countValid());

  constructor() {
    this.count.valueChanges.pipe(takeUntilDestroyed()).subscribe((value) => {
      this.countValue.set(value);
      this.submitted.set(false);
    });

    toObservable(computed(() => ({ id: this.postingId(), reload: this.reload() })))
      .pipe(
        tap(() => {
          this.loadFailed.set(false);
          this.loadAgentStatus();
        }),
        switchMap(({ id }) =>
          forkJoin([this.api.eligibleCount(id), this.api.history(id)]).pipe(
            catchError(() => {
              this.loadFailed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(([eligible, history]) => {
        this.eligible.set(eligible);
        this.history.set(history);
        if (this.count.value === null || this.count.value > maxStartCount(eligible)) {
          this.count.setValue(maxStartCount(eligible), { emitEvent: true });
        }
      });
  }

  protected retry() {
    this.reload.update((value) => value + 1);
  }

  private loadAgentStatus() {
    this.dashboardApi
      .agentStatus()
      .pipe(catchError(() => EMPTY))
      .subscribe((status) => this.agentStatus.set(status));
  }

  protected start(event: Event) {
    event.preventDefault();
    this.submitted.set(true);
    if (!this.countValid() || this.busy() || this.agentBlocked()) {
      return;
    }
    this.busy.set(true);
    this.api
      .start(this.postingId(), this.countValue()!)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: ({ runId }) => void this.router.navigateByUrl(screeningRunUrl(runId)),
        // The error interceptor shows the message. The numbers may be out of date now.
        error: () => this.retry(),
      });
  }

  protected runUrl(id: string) {
    return screeningRunUrl(id);
  }

  protected started(run: ScreeningRunSummary) {
    return formatDateTime(run.createdAt, this.language.active());
  }

  protected active(run: ScreeningRunSummary) {
    return isActive(run.status);
  }

  protected percent(run: ScreeningRunSummary) {
    return progressPercent(run.assessedCount, run.totalCount);
  }
}
