import { Component, computed, inject, signal } from '@angular/core';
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
import { ForwardStage, PIPELINE_STAGES, PipelineItem } from '../pipeline.models';
import { RejectDialogComponent } from '../reject-dialog/reject-dialog.component';

@Component({
  selector: 'app-pipeline-board',
  imports: [
    RouterLink,
    TranslocoPipe,
    ApplicationCardComponent,
    ApplicationDrawerComponent,
    RejectDialogComponent,
  ],
  templateUrl: './pipeline-board.component.html',
  styleUrl: './pipeline-board.component.scss',
})
export class PipelineBoardComponent {
  private readonly api = inject(PipelineApiService);
  private readonly postingsApi = inject(JobPostingsApiService);

  protected readonly postingsUrl = JOB_POSTINGS_URL;
  protected readonly postings = signal<JobPostingSummary[] | undefined>(undefined);
  protected readonly postingsFailed = signal(false);
  protected readonly selectedId = signal<string | undefined>(undefined);
  protected readonly items = signal<PipelineItem[] | undefined>(undefined);
  protected readonly itemsFailed = signal(false);
  protected readonly busy = signal(false);
  protected readonly openId = signal<string | undefined>(undefined);
  protected readonly detailVersion = signal(0);
  protected readonly rejecting = signal<PipelineItem | undefined>(undefined);

  protected readonly columns = computed(() => {
    const items = this.items() ?? [];
    return PIPELINE_STAGES.map((stage) => ({
      stage,
      items: items.filter((item) => item.stage === stage),
    }));
  });

  constructor() {
    this.loadPostings();

    toObservable(this.selectedId)
      .pipe(
        tap(() => {
          this.items.set(undefined);
          this.itemsFailed.set(false);
        }),
        switchMap((id) => (id ? this.loadItems(id) : EMPTY)),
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
    const id = this.selectedId();
    if (id) {
      this.itemsFailed.set(false);
      this.loadItems(id).subscribe((items) => this.items.set(items));
    }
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
        this.selectedId.set(withApplications[0]?.id);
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
        const postingId = this.selectedId();
        if (postingId) {
          this.loadItems(postingId).subscribe((items) => this.items.set(items));
        }
      },
      error: () => undefined,
    });
  }
}
