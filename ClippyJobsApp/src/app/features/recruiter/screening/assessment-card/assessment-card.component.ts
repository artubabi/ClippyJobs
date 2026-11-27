import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { CvFlagsComponent } from '../../pipeline/cv-flags/cv-flags.component';
import { PIPELINE_URL } from '../../pipeline/pipeline.urls';
import { Assessment } from '../screening.models';

@Component({
  selector: 'app-assessment-card',
  imports: [RouterLink, TranslocoPipe, CvFlagsComponent],
  templateUrl: './assessment-card.component.html',
  styleUrl: './assessment-card.component.scss',
})
export class AssessmentCardComponent {
  protected readonly pipelineUrl = PIPELINE_URL;

  readonly assessment = input.required<Assessment>();
  readonly postingId = input.required<string>();
}
