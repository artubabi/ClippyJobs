import {
  Component,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { REJECTION_REASON_MAX_LENGTH } from '../pipeline.models';

const FOCUSABLE = 'button:not([disabled]), textarea:not([disabled])';

@Component({
  selector: 'app-reject-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe],
  templateUrl: './reject-dialog.component.html',
  styleUrl: './reject-dialog.component.scss',
  host: { '(keydown)': 'onKeydown($event)' },
})
export class RejectDialogComponent {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly textarea = viewChild.required<ElementRef<HTMLTextAreaElement>>('reasonField');

  readonly referenceNumber = input.required<string>();
  readonly busy = input(false);

  readonly confirmed = output<string>();
  readonly cancelled = output();

  protected readonly maxLength = REJECTION_REASON_MAX_LENGTH;
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [
      (control) => (String(control.value).trim() ? null : { required: true }),
      Validators.maxLength(REJECTION_REASON_MAX_LENGTH),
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

  protected onKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      event.stopPropagation();
      this.cancelled.emit();
      return;
    }
    if (event.key === 'Tab') {
      this.keepFocusInside(event);
    }
  }

  private keepFocusInside(event: KeyboardEvent) {
    const items = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>(FOCUSABLE));
    const first = items[0];
    const last = items[items.length - 1];
    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  }
}
