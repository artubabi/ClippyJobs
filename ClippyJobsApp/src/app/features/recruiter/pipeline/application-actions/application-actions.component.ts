import { Component, computed, input, output } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import {
  ForwardStage,
  PipelineStage,
  canReject,
  canShortlist,
  forwardStage,
} from '../pipeline.models';

@Component({
  selector: 'app-application-actions',
  imports: [TranslocoPipe],
  templateUrl: './application-actions.component.html',
  styleUrl: './application-actions.component.scss',
})
export class ApplicationActionsComponent {
  readonly stage = input.required<PipelineStage>();
  readonly busy = input(false);

  readonly shortlist = output();
  readonly move = output<ForwardStage>();
  readonly reject = output();

  protected readonly showShortlist = computed(() => canShortlist(this.stage()));
  protected readonly forward = computed(() => forwardStage(this.stage()));
  protected readonly showReject = computed(() => canReject(this.stage()));
}
