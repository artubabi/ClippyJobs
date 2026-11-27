import {
  Component,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { FocusTrapDirective } from '../../../../core/a11y/focus-trap.directive';
import { SHORTLIST_REASON_MAX_LENGTH } from '../screening.models';

export type ShortlistDialogMode = 'accept' | 'dismiss';

@Component({
  selector: 'app-shortlist-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe],
  templateUrl: './shortlist-dialog.component.html',
  styleUrl: './shortlist-dialog.component.scss',
  hostDirectives: [FocusTrapDirective],
  host: { '(keydown.escape)': 'onEscape($event)' },
})
export class ShortlistDialogComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly mode = input.required<ShortlistDialogMode>();
  /** Accept only: how many candidates are selected and whether that differs from the proposal. */
  readonly count = input(0);
  readonly modified = input(false);
  readonly busy = input(false);

  /** Emits the reason of a dismissal and an empty string for an acceptance. */
  readonly confirmed = output<string>();
  readonly cancelled = output();

  protected readonly maxLength = SHORTLIST_REASON_MAX_LENGTH;
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [
      (control) => (String(control.value).trim() ? null : { required: true }),
      Validators.maxLength(SHORTLIST_REASON_MAX_LENGTH),
    ],
  });
  protected readonly submitted = signal(false);

  constructor() {
    afterNextRender(() =>
      this.host.nativeElement.querySelector<HTMLElement>('[data-initial-focus]')?.focus(),
    );
  }

  protected errorKey() {
    if (!this.submitted() || this.reason.valid) {
      return undefined;
    }
    return this.reason.errors?.['required'] ? 'validation.required' : 'validation.too_long';
  }

  protected confirm(event: Event) {
    event.preventDefault();
    if (this.mode() === 'accept') {
      this.confirmed.emit('');
      return;
    }
    this.submitted.set(true);
    if (this.reason.valid) {
      this.confirmed.emit(this.reason.value.trim());
    }
  }

  protected onEscape(event: Event) {
    event.stopPropagation();
    this.cancel();
  }

  /** A request is in flight, so the dialog stays until it has answered. */
  protected cancel() {
    if (!this.busy()) {
      this.cancelled.emit();
    }
  }
}
