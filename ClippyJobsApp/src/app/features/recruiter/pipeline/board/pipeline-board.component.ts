import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, Observable, catchError, finalize, switchMap, tap } from 'rxjs';
import { JobPostingSummary } from '../../job-postings/job-posting.models';
import { JobPostingsApiService } from '../../job-postings/job-postings-api.service';
import { JOB_POSTINGS_URL } from '../../job-postings/job-postings.urls';
import { ApplicationCardComponent } from '../application-card/application-card.component';
import { ApplicationDrawerComponent } from '../application-drawer/application-drawer.component';
import { PipelineApiService } from '../pipeline-api.service';
import { ForwardStage, PIPELINE_STAGES, PipelineItem, UnshortlistTarget } from '../pipeline.models';
import { RejectDialogComponent } from '../reject-dialog/reject-dialog.component';
import { UnshortlistDialogComponent } from '../unshortlist-dialog/unshortlist-dialog.component';

@Component({
  selector: 'app-pipeline-board',
  imports: [
    RouterLink,
    TranslocoPipe,
    ApplicationCardComponent,
    ApplicationDrawerComponent,
    RejectDialogComponent,
    UnshortlistDialogComponent,
  ],
  templateUrl: './pipeline-board.component.html',
  styleUrl: './pipeline-board.component.scss',
})
export class PipelineBoardComponent {
  private readonly api = inject(PipelineApiService);
  private readonly postingsApi = inject(JobPostingsApiService);

  /** Posting and application to show first, from the query string (links from the screening run). */
  readonly posting = input<string>();
  readonly application = input<string>();

  protected readonly postingsUrl = JOB_POSTINGS_URL;
  protected readonly postings = signal<JobPostingSummary[] | undefined>(undefined);
  protected readonly postingsFailed = signal(false);
  protected readonly selectedId = signal<string | undefined>(undefined);
  protected readonly items = signal<PipelineItem[] | undefined>(undefined);
  protected readonly itemsFailed = signal(false);
  protected readonly busy = signal(false);
  protected readonly openId = signal<string | undefined>(undefined);
  private readonly reload = signal(0);
  protected readonly detailVersion = signal(0);
  protected readonly rejecting = signal<PipelineItem | undefined>(undefined);
  protected readonly unshortlisting = signal<
    { item: PipelineItem; target: UnshortlistTarget } | undefined
  >(undefined);

  protected readonly columns = computed(() => {
    const items = this.items() ?? [];
    return PIPELINE_STAGES.map((stage) => ({
      stage,
      items: items.filter((item) => item.stage === stage),
    }));
  });

  constructor() {
    this.loadPostings();

    effect(() => {
      const requested = this.application();
      if (requested) {
        this.openId.set(requested);
      }
    });

    let shownId: string | undefined;
    toObservable(computed(() => ({ id: this.selectedId(), reload: this.reload() })))
      .pipe(
        tap(({ id }) => {
          this.itemsFailed.set(false);
          if (id !== shownId) {
            shownId = id;
            this.items.set(undefined);
          }
        }),
        switchMap(({ id }) => (id ? this.loadItems(id) : EMPTY)),
        takeUntilDestroyed(),
      )
      .subscribe((items) => this.items.set(items));
  }

  protected select(id: string) {
    this.selectedId.set(id);
  }

  protected retryPostings() {
    this.loadPostings();
  }

  protected retryItems() {
    this.reload.update((count) => count + 1);
  }

  protected openDetail(item: PipelineItem) {
    this.openId.set(item.id);
  }

  protected shortlist(id: string) {
    this.decide(this.api.shortlist(id));
  }

  protected move(id: string, stage: ForwardStage) {
    this.decide(this.api.move(id, stage));
  }

  protected askReject(id: string) {
    this.rejecting.set(this.items()?.find((item) => item.id === id));
  }

  protected reject(reason: string) {
    const item = this.rejecting();
    if (item) {
      this.decide(this.api.reject(item.id, reason), () => this.rejecting.set(undefined));
    }
  }

  protected askUnshortlist(id: string, target: UnshortlistTarget) {
    const item = this.items()?.find((candidate) => candidate.id === id);
    this.unshortlisting.set(item ? { item, target } : undefined);
  }

  protected unshortlist(reason: string | null) {
    const request = this.unshortlisting();
    if (request) {
      this.decide(this.api.unshortlist(request.item.id, reason), () =>
        this.unshortlisting.set(undefined),
      );
    }
  }

  private loadPostings() {
    this.postingsFailed.set(false);
    this.postingsApi
      .list()
      .pipe(
        catchError(() => {
          this.postingsFailed.set(true);
          return EMPTY;
        }),
      )
      .subscribe((postings) => {
        const withApplications = postings.filter((posting) => posting.status !== 'Draft');
        this.postings.set(withApplications);
        const requested = withApplications.find((posting) => posting.id === this.posting());
        this.selectedId.set((requested ?? withApplications[0])?.id);
      });
  }

  private loadItems(postingId: string): Observable<PipelineItem[]> {
    return this.api.listByPosting(postingId).pipe(
      catchError(() => {
        this.itemsFailed.set(true);
        return EMPTY;
      }),
    );
  }

  private decide(request: Observable<void>, afterSuccess?: () => void) {
    this.busy.set(true);
    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        afterSuccess?.();
        this.detailVersion.update((version) => version + 1);
        this.reload.update((count) => count + 1);
      },
      error: () => undefined,
    });
  }
}
