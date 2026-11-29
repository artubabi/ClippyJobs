import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { formatDate } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { fairnessAuditUrl } from '../../fairness/fairness.urls';
import { FairnessStartDialogComponent } from '../../fairness/start-dialog/fairness-start-dialog.component';
import { JOB_POSTING_STATUSES, JobPostingStatus, JobPostingSummary } from '../job-posting.models';
import { JobPostingsApiService } from '../job-postings-api.service';
import { NEW_JOB_POSTING_URL, jobPostingUrl } from '../job-postings.urls';

@Component({
  selector: 'app-job-postings-list',
  imports: [RouterLink, TranslocoPipe, SheetComponent, FairnessStartDialogComponent],
  templateUrl: './job-postings-list.component.html',
  styleUrl: './job-postings-list.component.scss',
})
export class JobPostingsListComponent {
  private readonly api = inject(JobPostingsApiService);
  private readonly language = inject(LanguageService);
  private readonly router = inject(Router);

  protected readonly statuses = JOB_POSTING_STATUSES;
  protected readonly newPostingUrl = NEW_JOB_POSTING_URL;
  protected readonly filter = signal<JobPostingStatus | undefined>(undefined);
  protected readonly postings = signal<JobPostingSummary[] | undefined>(undefined);
  protected readonly loadFailed = signal(false);
  protected readonly auditPosting = signal<JobPostingSummary | undefined>(undefined);

  constructor() {
    toObservable(this.filter)
      .pipe(
        tap(() => this.startLoading()),
        switchMap((status) => this.loadPostings(status)),
        takeUntilDestroyed(),
      )
      .subscribe((postings) => this.postings.set(postings));
  }

  protected select(status: JobPostingStatus | undefined) {
    this.filter.set(status);
  }

  protected retry() {
    const status = this.filter();
    this.startLoading();
    this.loadPostings(status).subscribe((postings) => this.postings.set(postings));
  }

  protected postingUrl(id: string) {
    return jobPostingUrl(id);
  }

  protected created(posting: JobPostingSummary) {
    return formatDate(posting.createdAt, this.language.active());
  }

  protected openAudit(posting: JobPostingSummary) {
    this.auditPosting.set(posting);
  }

  protected closeAudit() {
    this.auditPosting.set(undefined);
  }

  protected auditStarted(auditId: string) {
    this.auditPosting.set(undefined);
    void this.router.navigateByUrl(fairnessAuditUrl(auditId));
  }

  private startLoading() {
    this.postings.set(undefined);
    this.loadFailed.set(false);
  }

  private loadPostings(status: JobPostingStatus | undefined) {
    return this.api.list(status).pipe(
      catchError(() => {
        this.loadFailed.set(true);
        return EMPTY;
      }),
    );
  }
}
