import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';

@Component({
  selector: 'app-cv-flags',
  imports: [TranslocoPipe],
  templateUrl: './cv-flags.component.html',
  styleUrl: './cv-flags.component.scss',
})
export class CvFlagsComponent {
  readonly flags = input.required<string[]>();
  readonly explain = input(false);
}
