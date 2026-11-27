import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, Observable, catchError, filter, finalize, switchMap } from 'rxjs';
import { ApiError } from '../../../../core/http/api-error';
import { formatDate } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import {
  JOB_POSTING_LIMITS,
  JobPosting,
  JobRequirement,
  REQUIREMENT_KINDS,
  REQUIREMENT_WEIGHTS,
  RequirementKind,
} from '../job-posting.models';
import { JobPostingsApiService } from '../job-postings-api.service';
import { JOB_POSTINGS_URL, jobPostingUrl } from '../job-postings.urls';
import { ScreeningPanelComponent } from '../../screening/screening-panel/screening-panel.component';

type FieldErrors = Record<string, string[]>;

const FEEDBACK_KEY_PREFIX = 'jobPostings.editor.feedback.';
const KNOWN_VALIDATION_CODES = ['required', 'too_long', 'out_of_range'];
const DEFAULT_WEIGHT = 3;

function clientErrorKey(errors: ValidationErrors | null) {
  if (errors?.['required']) {
    return 'validation.required';
  }
  return errors?.['maxlength'] ? 'validation.too_long' : 'validation.out_of_range';
}

function serverErrorKey(code: string) {
  return KNOWN_VALIDATION_CODES.includes(code) ? `validation.${code}` : 'errors.validation_failed';
}

@Component({
  selector: 'app-job-posting-editor',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    TranslocoPipe,
    SheetComponent,
    ScreeningPanelComponent,
  ],
  templateUrl: './job-posting-editor.component.html',
  styleUrl: './job-posting-editor.component.scss',
})
export class JobPostingEditorComponent {
  private readonly api = inject(JobPostingsApiService);
  private readonly router = inject(Router);
  private readonly language = inject(LanguageService);
  private readonly formBuilder = inject(FormBuilder).nonNullable;

  readonly id = input<string>();

  protected readonly limits = JOB_POSTING_LIMITS;
  protected readonly kinds = REQUIREMENT_KINDS;
  protected readonly weights = REQUIREMENT_WEIGHTS;
  protected readonly backUrl = JOB_POSTINGS_URL;

  protected readonly postingForm = this.formBuilder.group({
    title: ['', [Validators.required, Validators.maxLength(JOB_POSTING_LIMITS.title)]],
    description: ['', [Validators.required, Validators.maxLength(JOB_POSTING_LIMITS.description)]],
  });
  protected readonly requirementForm = this.formBuilder.group({
    description: [
      '',
      [Validators.required, Validators.maxLength(JOB_POSTING_LIMITS.requirementDescription)],
    ],
    kind: ['Mandatory' as RequirementKind, Validators.required],
    weight: [DEFAULT_WEIGHT, [Validators.required, Validators.min(1), Validators.max(5)]],
  });

  protected readonly posting = signal<JobPosting | undefined>(undefined);
  protected readonly loadFailed = signal(false);
  protected readonly busy = signal(false);
  protected readonly feedbackKey = signal<string | undefined>(undefined);
  protected readonly postingErrors = signal<FieldErrors>({});
  protected readonly requirementErrors = signal<FieldErrors>({});
  private readonly postingSubmitted = signal(false);
  private readonly requirementSubmitted = signal(false);

  protected readonly isNew = computed(() => this.id() === undefined);
  protected readonly status = computed(() => this.posting()?.status ?? 'Draft');
  protected readonly readOnly = computed(() => this.status() === 'Closed');
  protected readonly mandatoryCount = computed(
    () => this.posting()?.requirements.filter((item) => item.kind === 'Mandatory').length ?? 0,
  );
  protected readonly showPublish = computed(() => !this.isNew() && this.status() === 'Draft');
  protected readonly showClose = computed(() => this.status() === 'Published');
  protected readonly onlyMandatoryIsLast = computed(
    () => this.status() === 'Published' && this.mandatoryCount() === 1,
  );

  constructor() {
    this.feedbackKey.set(this.router.currentNavigation()?.extras.state?.['feedbackKey']);

    toObservable(this.id)
      .pipe(
        filter((id): id is string => id !== undefined),
        switchMap((id) =>
          this.api.get(id).pipe(
            catchError(() => {
              this.loadFailed.set(true);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((posting) => this.show(posting));

    this.postingForm.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.postingErrors.set({}));
    this.requirementForm.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.requirementErrors.set({}));
  }

  protected date(isoDate: string) {
    return formatDate(isoDate, this.language.active());
  }

  protected postingError(name: 'title' | 'description') {
    return this.fieldError(
      this.postingForm.controls[name],
      this.postingErrors()[name],
      this.postingSubmitted(),
    );
  }

  protected requirementError(name: 'description' | 'kind' | 'weight') {
    return this.fieldError(
      this.requirementForm.controls[name],
      this.requirementErrors()[name],
      this.requirementSubmitted(),
    );
  }

  protected actionHintKey() {
    if (this.readOnly() || this.isNew()) {
      return undefined;
    }
    if (this.postingForm.dirty) {
      return 'jobPostings.editor.unsavedHint';
    }
    return this.showPublish() && this.mandatoryCount() === 0
      ? 'jobPostings.editor.publishHint'
      : undefined;
  }

  protected canPublish() {
    return this.showPublish() && this.mandatoryCount() > 0 && !this.postingForm.dirty;
  }

  protected canClose() {
    return this.showClose() && !this.postingForm.dirty;
  }

  protected canRemove(requirement: JobRequirement) {
    return !this.readOnly() && !(this.onlyMandatoryIsLast() && requirement.kind === 'Mandatory');
  }

  protected save() {
    this.postingSubmitted.set(true);
    if (this.postingForm.invalid) {
      return;
    }

    const input = this.postingForm.getRawValue();
    const current = this.posting();
    if (!current) {
      this.perform(
        this.api.create(input),
        (created) =>
          void this.router.navigateByUrl(jobPostingUrl(created.id), {
            replaceUrl: true,
            state: { feedbackKey: `${FEEDBACK_KEY_PREFIX}created` },
          }),
        this.postingErrors,
      );
      return;
    }

    this.perform(
      this.api.update(current.id, input),
      (updated) => {
        this.show(updated);
        this.feedbackKey.set(`${FEEDBACK_KEY_PREFIX}saved`);
      },
      this.postingErrors,
    );
  }

  protected publish() {
    this.changeStatus((id) => this.api.publish(id), 'published');
  }

  protected close() {
    this.changeStatus((id) => this.api.close(id), 'closed');
  }

  protected addRequirement() {
    const current = this.posting();
    this.requirementSubmitted.set(true);
    if (!current || this.requirementForm.invalid) {
      return;
    }

    this.perform(
      this.api.addRequirement(current.id, this.requirementForm.getRawValue()),
      (updated) => {
        this.update(updated);
        this.requirementForm.controls.description.reset('');
        this.requirementSubmitted.set(false);
        this.feedbackKey.set(`${FEEDBACK_KEY_PREFIX}requirementAdded`);
      },
      this.requirementErrors,
    );
  }

  protected removeRequirement(requirement: JobRequirement) {
    const current = this.posting();
    if (!current) {
      return;
    }

    this.perform(this.api.removeRequirement(current.id, requirement.id), (updated) => {
      this.update(updated);
      this.feedbackKey.set(`${FEEDBACK_KEY_PREFIX}requirementRemoved`);
    });
  }

  private changeStatus(request: (id: string) => Observable<JobPosting>, feedback: string) {
    const current = this.posting();
    if (!current) {
      return;
    }

    this.perform(request(current.id), (updated) => {
      this.update(updated);
      this.feedbackKey.set(`${FEEDBACK_KEY_PREFIX}${feedback}`);
    });
  }

  private perform(
    request: Observable<JobPosting>,
    onSuccess: (posting: JobPosting) => void,
    errors?: { set(value: FieldErrors): void },
  ) {
    this.busy.set(true);
    this.feedbackKey.set(undefined);
    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: onSuccess,
      error: (error: unknown) => {
        if (error instanceof ApiError) {
          errors?.set(error.fieldErrors);
        }
      },
    });
  }

  private show(posting: JobPosting) {
    this.postingForm.reset({ title: posting.title, description: posting.description });
    this.postingSubmitted.set(false);
    this.update(posting);
  }

  private update(posting: JobPosting) {
    this.posting.set(posting);
    if (posting.status === 'Closed') {
      this.postingForm.disable({ emitEvent: false });
      this.requirementForm.disable({ emitEvent: false });
    } else {
      this.postingForm.enable({ emitEvent: false });
      this.requirementForm.enable({ emitEvent: false });
    }
  }

  private fieldError(
    control: AbstractControl,
    serverCodes: string[] | undefined,
    submitted: boolean,
  ) {
    if (serverCodes?.length) {
      return serverErrorKey(serverCodes[0]);
    }
    return control.invalid && (control.touched || submitted)
      ? clientErrorKey(control.errors)
      : undefined;
  }
}
