import { Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError } from 'rxjs';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { JobPostingSummary } from '../../job-postings/job-posting.models';
import { JobPostingsApiService } from '../../job-postings/job-postings-api.service';
import { JOB_POSTINGS_URL } from '../../job-postings/job-postings.urls';
import { ScreeningPanelComponent } from '../screening-panel/screening-panel.component';

@Component({
  selector: 'app-screening-page',
  imports: [RouterLink, TranslocoPipe, SheetComponent, ScreeningPanelComponent],
  templateUrl: './screening-page.component.html',
  styleUrl: './screening-page.component.scss',
})
export class ScreeningPageComponent {
  private readonly postingsApi = inject(JobPostingsApiService);

  /** Preselected posting from the `posting` query parameter. */
  readonly posting = input<string>();

  protected readonly postingsUrl = JOB_POSTINGS_URL;
  protected readonly postings = signal<JobPostingSummary[] | undefined>(undefined);
  protected readonly failed = signal(false);
  protected readonly selectedId = signal<string | undefined>(undefined);

  constructor() {
    this.load();
  }

  protected select(id: string) {
    this.selectedId.set(id);
  }

  protected load() {
    this.failed.set(false);
    this.postingsApi
      .list()
      .pipe(
        catchError(() => {
          this.failed.set(true);
          return EMPTY;
        }),
      )
      .subscribe((postings) => {
        const screenable = postings.filter((posting) => posting.status !== 'Draft');
        this.postings.set(screenable);
        const requested = screenable.find((posting) => posting.id === this.posting());
        this.selectedId.set((requested ?? screenable[0])?.id);
      });
  }
}
