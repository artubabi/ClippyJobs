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
import { REASON_MAX_LENGTH, UnshortlistTarget } from '../pipeline.models';

@Component({
  selector: 'app-unshortlist-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe],
  templateUrl: './unshortlist-dialog.component.html',
  styleUrl: './unshortlist-dialog.component.scss',
  hostDirectives: [FocusTrapDirective],
  host: { '(keydown.escape)': 'onEscape($event)' },
})
export class UnshortlistDialogComponent {
  private readonly textarea = viewChild.required<ElementRef<HTMLTextAreaElement>>('reasonField');

  readonly referenceNumber = input.required<string>();
  readonly target = input.required<UnshortlistTarget>();
  readonly busy = input(false);

  /** The trimmed reason, or null when the recruiter gave none. */
  readonly confirmed = output<string | null>();
  readonly cancelled = output();

  protected readonly maxLength = REASON_MAX_LENGTH;
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.maxLength(REASON_MAX_LENGTH)],
  });
  protected readonly submitted = signal(false);

  constructor() {
    afterNextRender(() => this.textarea().nativeElement.focus());
  }

  protected tooLong() {
    return this.submitted() && this.reason.invalid;
  }

  protected confirm(event: Event) {
    event.preventDefault();
    this.submitted.set(true);
    if (this.reason.valid) {
      this.confirmed.emit(this.reason.value.trim() || null);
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
