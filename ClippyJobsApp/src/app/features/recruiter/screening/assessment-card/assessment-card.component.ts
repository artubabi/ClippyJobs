import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { CvFlagsComponent } from '../../pipeline/cv-flags/cv-flags.component';
import { Assessment } from '../screening.models';

/** The agent's assessment of one application. The host projects its own links below it. */
@Component({
  selector: 'app-assessment-card',
  imports: [TranslocoPipe, CvFlagsComponent],
  templateUrl: './assessment-card.component.html',
  styleUrl: './assessment-card.component.scss',
  host: { '[class.embedded]': 'embedded()' },
})
export class AssessmentCardComponent {
  readonly assessment = input.required<Assessment>();
  /**
   * Shown inside a view that already names the application and explains its flags, such as the
   * application drawer. The card then shows neither, so the flags are not listed twice.
   */
  readonly embedded = input(false);
}
