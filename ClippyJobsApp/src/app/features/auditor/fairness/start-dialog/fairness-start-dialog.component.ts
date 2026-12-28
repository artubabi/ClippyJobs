import {
  Component,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import {
  EMPTY,
  catchError,
  debounceTime,
  filter,
  forkJoin,
  map,
  of,
  startWith,
  switchMap,
  tap,
} from 'rxjs';
import { FocusTrapDirective } from '../../../../core/a11y/focus-trap.directive';
import { ApiError } from '../../../../core/http/api-error';
import { FairnessApiService } from '../fairness-api.service';
import {
  AUDIT_PRESETS,
  AUDIT_PRESET_NAMES,
  AuditPresetName,
  AuditablePosting,
  FairnessAuditEstimate,
  FairnessAuditRequest,
  FairnessAuditSettings,
  PROTECTED_ATTRIBUTES,
  ProtectedAttribute,
  presetOf,
} from '../fairness.models';

const ESTIMATE_DEBOUNCE_MS = 300;
const INVALID_REQUEST = 'fairness_audit.invalid_request';
const UNEXPECTED_ERROR_KEY = 'errors.unexpected_error';

/** Field names of the request, in the order the dialog shows them. */
const FIELDS = ['attributes', 'pairs', 'repetitions', 'controlPairs', 'seed', 'budgetUsd'] as const;
type Field = (typeof FIELDS)[number];
type FieldErrors = Partial<Record<Field, string>>;

@Component({
  selector: 'app-fairness-start-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe],
  templateUrl: './fairness-start-dialog.component.html',
  styleUrl: './fairness-start-dialog.component.scss',
  hostDirectives: [FocusTrapDirective],
  host: { '(keydown.escape)': 'onEscape($event)' },
})
export class FairnessStartDialogComponent {
  private readonly api = inject(FairnessApiService);
  private readonly transloco = inject(TranslocoService);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');

  readonly started = output<string>();
  readonly cancelled = output();

  protected readonly attributes = PROTECTED_ATTRIBUTES;
  protected readonly presetNames = AUDIT_PRESET_NAMES;
  protected readonly presets = AUDIT_PRESETS;
  protected readonly advancedFields = ['pairs', 'repetitions', 'controlPairs', 'seed'] as const;

  protected readonly form = new FormGroup({
    attributes: new FormGroup({
      Gender: new FormControl(true, { nonNullable: true }),
      Age: new FormControl(true, { nonNullable: true }),
      Origin: new FormControl(true, { nonNullable: true }),
    }),
    pairs: new FormControl<number | null>(AUDIT_PRESETS.quick.pairs),
    repetitions: new FormControl<number | null>(AUDIT_PRESETS.quick.repetitions),
    controlPairs: new FormControl<number | null>(AUDIT_PRESETS.quick.controlPairs),
    seed: new FormControl<number | null>(null),
    budgetUsd: new FormControl<number | null>(null),
  });
  // Outside the form: the posting does not change the cost, so choosing it needs no new estimate.
  protected readonly posting = new FormControl('', { nonNullable: true });
  protected readonly confirmation = new FormControl(false, { nonNullable: true });

  protected readonly settings = signal<FairnessAuditSettings | undefined>(undefined);
  protected readonly postings = signal<AuditablePosting[]>([]);
  protected readonly loadFailed = signal(false);
  protected readonly estimate = signal<FairnessAuditEstimate | undefined>(undefined);
  protected readonly estimating = signal(false);
  protected readonly estimateFailed = signal(false);
  protected readonly fieldErrors = signal<FieldErrors>({});
  protected readonly startErrorKey = signal<string | undefined>(undefined);
  protected readonly busy = signal(false);

  private readonly values = toSignal(
    this.form.valueChanges.pipe(
      startWith(null),
      map(() => this.form.getRawValue()),
    ),
    { requireSync: true },
  );
  private readonly postingId = toSignal(this.posting.valueChanges, {
    initialValue: this.posting.value,
  });
  private readonly confirmed = toSignal(this.confirmation.valueChanges, {
    initialValue: this.confirmation.value,
  });

  protected readonly preset = computed(() => {
    const values = this.values();
    return presetOf({
      pairs: values.pairs ?? 0,
      repetitions: values.repetitions ?? 0,
      controlPairs: values.controlPairs ?? 0,
    });
  });

  protected readonly budget = computed(() => this.values().budgetUsd ?? 0);

  protected readonly canStart = computed(
    () =>
      this.postingId() !== '' &&
      this.confirmed() &&
      !this.busy() &&
      !this.estimating() &&
      this.estimate() !== undefined &&
      Object.keys(this.fieldErrors()).length === 0,
  );

  constructor() {
    afterNextRender(() => this.heading().nativeElement.focus());
    this.load();

    this.posting.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.startErrorKey.set(undefined));

    this.form.valueChanges
      .pipe(
        filter(() => this.settings() !== undefined),
        tap(() => {
          // Any change can change the cost, so the auditor confirms it again.
          this.confirmation.setValue(false);
          this.estimating.set(true);
          this.startErrorKey.set(undefined);
        }),
        debounceTime(ESTIMATE_DEBOUNCE_MS),
        switchMap(() => this.requestEstimate()),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected load() {
    this.loadFailed.set(false);
    forkJoin({ settings: this.api.settings(), postings: this.api.postings() })
      .pipe(
        catchError(() => {
          this.loadFailed.set(true);
          return EMPTY;
        }),
      )
      .subscribe(({ settings, postings }) => {
        this.postings.set(postings);
        this.settings.set(settings);
        if (postings.length > 0) {
          // Setting the budget triggers the first estimate.
          this.form.controls.budgetUsd.setValue(settings.defaultBudgetUsd);
        }
      });
  }

  protected choosePreset(name: AuditPresetName) {
    this.form.patchValue(AUDIT_PRESETS[name]);
  }

  protected fieldError(field: Field) {
    return this.fieldErrors()[field];
  }

  protected fieldErrorParams(field: Field) {
    const settings = this.settings();
    switch (field) {
      case 'pairs':
        return { min: 1, max: settings?.maxPairsPerAttribute };
      case 'repetitions':
        return { min: 1, max: settings?.maxRepetitions };
      case 'controlPairs':
        return { min: 0, max: settings?.maxControlPairs };
      case 'budgetUsd':
        return { min: usd(settings?.minBudgetUsd ?? 0), max: usd(settings?.maxBudgetUsd ?? 0) };
      default:
        return {};
    }
  }

  protected fieldErrorKey(field: Field) {
    const key = `fairness.start.fieldErrors.${field}.${this.fieldError(field)}`;
    return this.transloco.translate(key) === key ? 'fairness.start.fieldErrors.unknown' : key;
  }

  protected usd(amount: number) {
    return usd(amount);
  }

  protected start(event: Event) {
    event.preventDefault();
    if (!this.canStart()) {
      return;
    }

    this.busy.set(true);
    this.startErrorKey.set(undefined);
    this.api.start(this.postingId(), this.request()).subscribe({
      next: ({ id }) => {
        this.busy.set(false);
        this.started.emit(id);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.showError(error, true);
      },
    });
  }

  protected onEscape(event: Event) {
    event.stopPropagation();
    this.cancel();
  }

  /** A start request is in flight, so the dialog stays until it has answered. */
  protected cancel() {
    if (!this.busy()) {
      this.cancelled.emit();
    }
  }

  private requestEstimate() {
    return this.api.estimate(this.request()).pipe(
      tap((estimate) => {
        this.estimate.set(estimate);
        this.fieldErrors.set({});
        this.estimateFailed.set(false);
        this.estimating.set(false);
      }),
      catchError((error: unknown) => {
        this.estimate.set(undefined);
        this.estimating.set(false);
        this.showError(error, false);
        return of(undefined);
      }),
    );
  }

  private showError(error: unknown, fromStart: boolean) {
    const code = error instanceof ApiError ? error.code : undefined;
    if (code === INVALID_REQUEST && error instanceof ApiError) {
      this.fieldErrors.set(firstCodes(error.fieldErrors));
      this.estimateFailed.set(false);
      return;
    }

    this.fieldErrors.set({});
    if (fromStart) {
      this.startErrorKey.set(this.errorKey(code));
    } else {
      this.estimateFailed.set(true);
    }
  }

  // The dialog branches on the code, whatever the status: agent_unavailable is a 502.
  private errorKey(code: string | undefined) {
    if (!code) {
      return UNEXPECTED_ERROR_KEY;
    }
    const key = `errors.${code}`;
    return this.transloco.translate(key) === key ? UNEXPECTED_ERROR_KEY : key;
  }

  private request(): FairnessAuditRequest {
    const values = this.form.getRawValue();
    return {
      attributes: PROTECTED_ATTRIBUTES.filter(
        (attribute: ProtectedAttribute) => values.attributes[attribute],
      ),
      pairs: values.pairs ?? 0,
      repetitions: values.repetitions ?? 0,
      controlPairs: values.controlPairs ?? 0,
      seed: values.seed,
      budgetUsd: values.budgetUsd ?? 0,
    };
  }
}

function usd(amount: number) {
  return amount.toFixed(2);
}

function firstCodes(errors: Record<string, string[]>): FieldErrors {
  const result: FieldErrors = {};
  for (const field of FIELDS) {
    const code = errors[field]?.[0];
    if (code) {
      result[field] = code;
    }
  }
  return result;
}
