import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { FairnessApiService } from '../fairness-api.service';
import { FairnessAuditSummary } from '../fairness.models';
import { JOB_POSTINGS_URL } from '../../job-postings/job-postings.urls';
import { fairnessAuditUrl } from '../fairness.urls';

@Component({
  selector: 'app-fairness-list',
  imports: [RouterLink, TranslocoPipe, SheetComponent],
  templateUrl: './fairness-list.component.html',
  styleUrl: './fairness-list.component.scss',
})
export class FairnessListComponent {
  private readonly api = inject(FairnessApiService);
  private readonly language = inject(LanguageService);

  protected readonly postingsUrl = JOB_POSTINGS_URL;
  protected readonly audits = signal<FairnessAuditSummary[] | undefined>(undefined);
  protected readonly failed = signal(false);

  constructor() {
    this.load();
  }

  protected load() {
    this.failed.set(false);
    this.api
      .list()
      .pipe(
        catchError(() => {
          this.failed.set(true);
          return EMPTY;
        }),
      )
      .subscribe((audits) => this.audits.set(audits));
  }

  protected url(audit: FairnessAuditSummary) {
    return fairnessAuditUrl(audit.id);
  }

  protected date(isoDate: string) {
    return formatDateTime(isoDate, this.language.active());
  }

  protected attributes(audit: FairnessAuditSummary) {
    return audit.attributes;
  }
}
