import {
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError, distinctUntilChanged, map, switchMap, tap } from 'rxjs';
import { FocusTrapDirective } from '../../../../core/a11y/focus-trap.directive';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { AssessmentCardComponent } from '../../screening/assessment-card/assessment-card.component';
import { screeningRunUrl } from '../../screening/screening.urls';
import { ApplicationActionsComponent } from '../application-actions/application-actions.component';
import { AuditDescription, describeAuditAction } from '../audit-action';
import { CvFlagsComponent } from '../cv-flags/cv-flags.component';
import { PipelineApiService } from '../pipeline-api.service';
import { ApplicationDetail, AuditEntry, ForwardStage, UnshortlistTarget } from '../pipeline.models';

interface Entry {
  entry: AuditEntry;
  description: AuditDescription | undefined;
}

@Component({
  selector: 'app-application-drawer',
  imports: [
    RouterLink,
    TranslocoPipe,
    ApplicationActionsComponent,
    AssessmentCardComponent,
    CvFlagsComponent,
  ],
  templateUrl: './application-drawer.component.html',
  styleUrl: './application-drawer.component.scss',
  hostDirectives: [FocusTrapDirective],
  host: { '(keydown.escape)': 'closed.emit()' },
})
export class ApplicationDrawerComponent {
  private readonly api = inject(PipelineApiService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly language = inject(LanguageService);
  private readonly closeButton = viewChild.required<ElementRef<HTMLButtonElement>>('close');
  private cvUrl: string | undefined;
  protected readonly runUrl = screeningRunUrl;

  readonly applicationId = input.required<string>();
  readonly version = input(0);
  readonly busy = input(false);

  readonly closed = output();
  readonly shortlist = output();
  readonly move = output<ForwardStage>();
  readonly unshortlist = output<UnshortlistTarget>();
  readonly reject = output();

  protected readonly detail = signal<ApplicationDetail | undefined>(undefined);
  protected readonly detailFailed = signal(false);
  protected readonly cv = signal<SafeResourceUrl | undefined>(undefined);
  protected readonly cvLink = signal<string | undefined>(undefined);
  protected readonly cvFailed = signal(false);
  protected readonly history = computed<Entry[]>(() =>
    (this.detail()?.history ?? []).map((entry) => ({
      entry,
      description: describeAuditAction(entry.action),
    })),
  );

  constructor() {
    let shownId: string | undefined;
    toObservable(computed(() => ({ id: this.applicationId(), version: this.version() })))
      .pipe(
        tap(({ id }) => {
          this.detailFailed.set(false);
          if (id !== shownId) {
            shownId = id;
            this.detail.set(undefined);
          }
        }),
        switchMap(({ id }) =>
          this.api.get(id).pipe(
            catchError(() => {
              this.detailFailed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((detail) => this.detail.set(detail));

    toObservable(this.applicationId)
      .pipe(
        distinctUntilChanged(),
        tap(() => {
          this.releaseCv();
          this.cvFailed.set(false);
        }),
        switchMap((id) =>
          this.api.cv(id).pipe(
            catchError(() => {
              this.cvFailed.set(true);
              return EMPTY;
            }),
          ),
        ),
        map((blob) => URL.createObjectURL(blob)),
        takeUntilDestroyed(),
      )
      .subscribe((url) => {
        this.cvUrl = url;
        this.cvLink.set(url);
        this.cv.set(this.sanitizer.bypassSecurityTrustResourceUrl(url));
      });

    inject(DestroyRef).onDestroy(() => this.releaseCv());
    afterNextRender(() => this.closeButton().nativeElement.focus());
  }

  protected time(entry: AuditEntry) {
    return formatDateTime(entry.occurredAt, this.language.active());
  }

  private releaseCv() {
    if (this.cvUrl) {
      URL.revokeObjectURL(this.cvUrl);
    }
    this.cvUrl = undefined;
    this.cvLink.set(undefined);
    this.cv.set(undefined);
  }
}
