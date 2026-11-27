import { Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { finalize } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { PIPELINE_URL } from '../../pipeline/pipeline.urls';
import { ScreeningApiService } from '../screening-api.service';
import { Assessment, ShortlistProposal, reviewRows, sameSelection } from '../screening.models';
import {
  ShortlistDialogComponent,
  ShortlistDialogMode,
} from '../shortlist-dialog/shortlist-dialog.component';

@Component({
  selector: 'app-shortlist-review',
  imports: [RouterLink, TranslocoPipe, ShortlistDialogComponent],
  templateUrl: './shortlist-review.component.html',
  styleUrl: './shortlist-review.component.scss',
})
export class ShortlistReviewComponent {
  private readonly api = inject(ScreeningApiService);
  private readonly language = inject(LanguageService);

  readonly proposal = input.required<ShortlistProposal>();
  readonly assessments = input.required<Assessment[]>();
  readonly postingId = input.required<string>();

  /** Emitted after a decision, and after a rejected one, so that the page shows the current state. */
  readonly decided = output();

  protected readonly pipelineUrl = PIPELINE_URL;
  protected readonly dialog = signal<ShortlistDialogMode | undefined>(undefined);
  protected readonly busy = signal(false);

  // The recruiter's own choice. It counts only for the proposal and status it was made for, because the
  // polling replaces the proposal object and a decision replaces its status.
  private readonly choice = signal<{ key: string; ids: ReadonlySet<string> } | undefined>(
    undefined,
  );
  private readonly proposalKey = computed(() => `${this.proposal().id}:${this.proposal().status}`);
  protected readonly selected = computed<ReadonlySet<string>>(() => {
    const choice = this.choice();
    return choice?.key === this.proposalKey()
      ? choice.ids
      : new Set(this.proposal().items.map((item) => item.applicationId));
  });

  protected readonly pending = computed(() => this.proposal().status === 'PendingReview');
  protected readonly rows = computed(() => reviewRows(this.proposal(), this.assessments()));
  protected readonly modified = computed(() => !sameSelection(this.selected(), this.proposal()));

  protected toggle(applicationId: string, checked: boolean) {
    const next = new Set(this.selected());
    if (checked) {
      next.add(applicationId);
    } else {
      next.delete(applicationId);
    }
    this.choice.set({ key: this.proposalKey(), ids: next });
  }

  protected showAssessment(applicationId: string) {
    const card = document.getElementById(`assessment-${applicationId}`);
    card?.scrollIntoView({ block: 'start' });
    card?.focus();
  }

  protected confirm(reason: string) {
    const proposal = this.proposal();
    const request =
      this.dialog() === 'accept'
        ? this.api.acceptShortlist(proposal.id, [...this.selected()])
        : this.api.dismissShortlist(proposal.id, reason);
    this.busy.set(true);
    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        this.dialog.set(undefined);
        this.decided.emit();
      },
      error: (error: { status?: number }) => {
        // The error toast is shown by the interceptor. A 409 means the proposal was decided elsewhere.
        if (error.status === 409) {
          this.dialog.set(undefined);
          this.decided.emit();
        }
      },
    });
  }

  protected date(isoDate: string) {
    return formatDateTime(isoDate, this.language.active());
  }
}
