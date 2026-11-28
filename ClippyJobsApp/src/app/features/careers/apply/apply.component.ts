import { Component, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { EMPTY, catchError, filter, finalize, forkJoin, switchMap, tap } from 'rxjs';
import { ApiError } from '../../../core/http/api-error';
import { ErrorKey, describeErrorKey } from '../../../core/http/error-message';
import { SheetComponent } from '../../../shared/sheet/sheet.component';
import { CareersApiService } from '../careers-api.service';
import { CvOption, PublicPosting } from '../careers.models';
import { appliedUrl, postingUrl } from '../careers.urls';

@Component({
  selector: 'app-apply',
  imports: [ReactiveFormsModule, RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './apply.component.html',
  styleUrl: './apply.component.scss',
})
export class ApplyComponent {
  private readonly api = inject(CareersApiService);
  private readonly router = inject(Router);
  private readonly transloco = inject(TranslocoService);
  private readonly formBuilder = inject(FormBuilder).nonNullable;

  readonly id = input.required<string>();

  protected readonly form = this.formBuilder.group({
    cvName: ['', Validators.required],
  });
  protected readonly posting = signal<PublicPosting | undefined>(undefined);
  protected readonly cvs = signal<CvOption[]>([]);
  protected readonly loadFailed = signal(false);
  protected readonly notAvailable = signal(false);
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  protected readonly error = signal<ErrorKey | undefined>(undefined);

  constructor() {
    toObservable(this.id)
      .pipe(
        filter((id) => id.length > 0),
        tap(() => this.startLoading()),
        switchMap((id) => this.load(id)),
        takeUntilDestroyed(),
      )
      .subscribe(([posting, cvs]) => {
        this.posting.set(posting);
        this.cvs.set(cvs);
      });
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.error.set(undefined));
  }

  protected backUrl() {
    return postingUrl(this.id());
  }

  protected retry() {
    this.startLoading();
    this.load(this.id()).subscribe(([posting, cvs]) => {
      this.posting.set(posting);
      this.cvs.set(cvs);
    });
  }

  protected submit() {
    this.submitted.set(true);
    if (this.form.invalid || this.submitting()) {
      return;
    }

    this.submitting.set(true);
    this.error.set(undefined);
    const posting = this.posting();
    this.api
      .apply(this.id(), this.form.controls.cvName.value)
      .pipe(finalize(() => this.submitting.set(false)))
      .subscribe({
        next: (receipt) =>
          void this.router.navigateByUrl(appliedUrl(this.id()), {
            state: { referenceNumber: receipt.referenceNumber, postingTitle: posting?.title },
          }),
        error: (error: unknown) => {
          this.showError(error);
          if (isAlreadySubmitted(error)) {
            this.reloadCvs();
          }
        },
      });
  }

  private reloadCvs() {
    this.api
      .listCvs(this.id())
      .pipe(catchError(() => EMPTY))
      .subscribe((cvs) => {
        this.cvs.set(cvs);
        this.form.controls.cvName.reset('', { emitEvent: false });
        this.submitted.set(false);
      });
  }

  private startLoading() {
    this.posting.set(undefined);
    this.loadFailed.set(false);
    this.notAvailable.set(false);
  }

  private load(id: string) {
    return forkJoin([this.api.getPosting(id), this.api.listCvs(id)]).pipe(
      catchError((error: unknown) => {
        if (error instanceof ApiError && error.status === 404) {
          this.notAvailable.set(true);
        } else {
          this.loadFailed.set(true);
        }
        return EMPTY;
      }),
    );
  }

  private showError(error: unknown) {
    this.error.set(
      error instanceof ApiError
        ? describeErrorKey(this.transloco, error.status, error.code, error.correlationId)
        : describeErrorKey(this.transloco, 0, undefined, undefined),
    );
  }
}

function isAlreadySubmitted(error: unknown) {
  return (
    error instanceof ApiError &&
    error.status === 409 &&
    error.code === 'application.already_submitted'
  );
}
