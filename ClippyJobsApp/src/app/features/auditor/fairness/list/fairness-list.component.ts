import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { EMPTY, catchError } from 'rxjs';
import { formatDateTime } from '../../../../core/i18n/format-date';
import { LanguageService } from '../../../../core/i18n/language.service';
import { SheetComponent } from '../../../../shared/sheet/sheet.component';
import { FairnessApiService } from '../fairness-api.service';
import { FairnessAuditSummary } from '../fairness.models';
import { fairnessAuditUrl } from '../fairness.urls';
import { FairnessStartDialogComponent } from '../start-dialog/fairness-start-dialog.component';

@Component({
  selector: 'app-fairness-list',
  imports: [RouterLink, TranslocoPipe, SheetComponent, FairnessStartDialogComponent],
  templateUrl: './fairness-list.component.html',
  styleUrl: './fairness-list.component.scss',
})
export class FairnessListComponent {
  private readonly api = inject(FairnessApiService);
  private readonly language = inject(LanguageService);
  private readonly router = inject(Router);

  protected readonly audits = signal<FairnessAuditSummary[] | undefined>(undefined);
  protected readonly failed = signal(false);
  protected readonly starting = signal(false);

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

  protected openDialog() {
    this.starting.set(true);
  }

  protected closeDialog() {
    this.starting.set(false);
  }

  protected auditStarted(auditId: string) {
    this.starting.set(false);
    void this.router.navigateByUrl(fairnessAuditUrl(auditId));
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
