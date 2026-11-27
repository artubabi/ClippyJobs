import {
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { finalize } from 'rxjs';
import { ApiError } from '../../../../core/http/api-error';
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
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly proposal = input.required<ShortlistProposal>();
  readonly assessments = input.required<Assessment[]>();
  readonly postingId = input.required<string>();

  /** Emitted after a decision, and after a rejected one, so that the page shows the current state. */
  readonly decided = output();

  protected readonly pipelineUrl = PIPELINE_URL;
  protected readonly dialog = signal<ShortlistDialogMode | undefined>(undefined);
  protected readonly busy = signal(false);
  /** Selected candidates that the server refused to shortlist (rejected meanwhile), until the recruiter reacts. */
  protected readonly blocked = signal<ReadonlySet<string>>(new Set());
  private focusDecision = false;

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

  constructor() {
    // After a decision the reload removes the button that opened the dialog, so focus would fall back to the page.
    afterRenderEffect(() => {
      const pending = this.pending();
      if (this.focusDecision && !pending) {
        this.focusDecision = false;
        this.host.nativeElement.querySelector<HTMLElement>('.decision')?.focus();
      }
    });
  }

  protected toggle(applicationId: string, checked: boolean) {
    this.blocked.set(new Set());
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
    const requested = [...this.selected()];
    const request =
      this.dialog() === 'accept'
        ? this.api.acceptShortlist(proposal.id, requested)
        : this.api.dismissShortlist(proposal.id, reason);
    this.blocked.set(new Set());
    this.busy.set(true);
    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => {
        this.dialog.set(undefined);
        this.focusDecision = true;
        this.decided.emit();
      },
      error: (error: unknown) => {
        // The error toast is shown by the interceptor. Only the code tells what happened.
        if (!(error instanceof ApiError)) {
          return;
        }
        if (error.code === 'shortlist.already_decided') {
          // Decided elsewhere: show the current state.
          this.dialog.set(undefined);
          this.decided.emit();
        } else if (error.code === 'pipeline.transition_not_allowed') {
          // A selected application was rejected meanwhile: keep the selection and mark the candidates.
          this.dialog.set(undefined);
          this.blocked.set(blockedCandidates(error.fieldErrors, requested));
        } else if (error.code === 'pipeline.changed_concurrently') {
          // A selected application was changed meanwhile: keep the selection so that the recruiter can retry.
          this.dialog.set(undefined);
        }
      },
    });
  }

  protected date(isoDate: string) {
    return formatDateTime(isoDate, this.language.active());
  }
}

/** The server names the candidates as `applicationIds[i]`, where i is the position in the request. */
function blockedCandidates(
  fieldErrors: Record<string, string[]>,
  requested: string[],
): ReadonlySet<string> {
  const ids = new Set<string>();
  for (const field of Object.keys(fieldErrors)) {
    const index = /^applicationIds\[(\d+)\]$/.exec(field)?.[1];
    if (index !== undefined && requested[Number(index)] !== undefined) {
      ids.add(requested[Number(index)]);
    }
  }
  return ids;
}
