import {
  Component,
  ElementRef,
  afterNextRender,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { FocusTrapDirective } from '../../../../core/a11y/focus-trap.directive';
import { REASON_MAX_LENGTH } from '../pipeline.models';

@Component({
  selector: 'app-reject-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe],
  templateUrl: './reject-dialog.component.html',
  styleUrl: './reject-dialog.component.scss',
  hostDirectives: [FocusTrapDirective],
  host: { '(keydown.escape)': 'onEscape($event)' },
})
export class RejectDialogComponent {
  private readonly textarea = viewChild.required<ElementRef<HTMLTextAreaElement>>('reasonField');

  readonly referenceNumber = input.required<string>();
  readonly busy = input(false);

  readonly confirmed = output<string>();
  readonly cancelled = output();

  protected readonly maxLength = REASON_MAX_LENGTH;
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [
      (control) => (String(control.value).trim() ? null : { required: true }),
      Validators.maxLength(REASON_MAX_LENGTH),
    ],
  });
  protected readonly submitted = signal(false);

  constructor() {
    afterNextRender(() => this.textarea().nativeElement.focus());
  }

  protected errorKey() {
    if (!this.submitted() || this.reason.valid) {
      return undefined;
    }
    return this.reason.errors?.['required'] ? 'validation.required' : 'validation.too_long';
  }

  protected confirm(event: Event) {
    event.preventDefault();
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
