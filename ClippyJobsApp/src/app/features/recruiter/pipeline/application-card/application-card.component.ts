import { Component, inject, input, output } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { formatDate } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { ApplicationActionsComponent } from '../application-actions/application-actions.component';
import { CvFlagsComponent } from '../cv-flags/cv-flags.component';
import { ForwardStage, PipelineItem, UnshortlistTarget } from '../pipeline.models';

@Component({
  selector: 'app-application-card',
  imports: [TranslocoPipe, ApplicationActionsComponent, CvFlagsComponent],
  templateUrl: './application-card.component.html',
  styleUrl: './application-card.component.scss',
})
export class ApplicationCardComponent {
  private readonly language = inject(LanguageService);

  readonly item = input.required<PipelineItem>();
  readonly busy = input(false);

  readonly open = output();
  readonly shortlist = output();
  readonly move = output<ForwardStage>();
  readonly unshortlist = output<UnshortlistTarget>();
  readonly reject = output();

  protected submitted() {
    return formatDate(this.item().submittedAt, this.language.active());
  }
}
