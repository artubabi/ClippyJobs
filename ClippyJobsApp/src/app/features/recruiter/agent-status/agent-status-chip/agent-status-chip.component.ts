import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { AgentStatus } from '../agent-status.models';

/** The agent status in words, with its explanation unless the caller shows its own. */
@Component({
  selector: 'app-agent-status-chip',
  imports: [TranslocoPipe],
  templateUrl: './agent-status-chip.component.html',
  styleUrl: './agent-status-chip.component.scss',
})
export class AgentStatusChipComponent {
  readonly status = input.required<AgentStatus>();
  readonly explain = input(true);
}
