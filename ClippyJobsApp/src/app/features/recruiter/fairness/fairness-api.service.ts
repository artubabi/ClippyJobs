import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { FairnessAudit, FairnessAuditSummary } from './fairness.models';

// Reads are shown with an inline message and a retry instead of a toast
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class FairnessApiService {
  private readonly http = inject(HttpClient);

  list() {
    return this.http.get<FairnessAuditSummary[]>(`${API_BASE_URL}/fairness-audits`, {
      context: INLINE_ERRORS,
    });
  }

  get(auditId: string) {
    return this.http.get<FairnessAudit>(`${API_BASE_URL}/fairness-audits/${auditId}`, {
      context: INLINE_ERRORS,
    });
  }
}
