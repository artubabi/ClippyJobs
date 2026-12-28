import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import {
  AuditablePosting,
  FairnessAudit,
  FairnessAuditEstimate,
  FairnessAuditRequest,
  FairnessAuditSettings,
  FairnessAuditSummary,
} from './fairness.models';

// Every call of the fairness pages shows its errors inline instead of a toast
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

  postings() {
    return this.http.get<AuditablePosting[]>(`${API_BASE_URL}/fairness-audits/postings`, {
      context: INLINE_ERRORS,
    });
  }

  settings() {
    return this.http.get<FairnessAuditSettings>(`${API_BASE_URL}/fairness-audits/settings`, {
      context: INLINE_ERRORS,
    });
  }

  estimate(request: FairnessAuditRequest) {
    return this.http.post<FairnessAuditEstimate>(
      `${API_BASE_URL}/fairness-audits/estimate`,
      request,
      { context: INLINE_ERRORS },
    );
  }

  start(postingId: string, request: FairnessAuditRequest) {
    return this.http.post<{ id: string }>(
      `${API_BASE_URL}/job-postings/${postingId}/fairness-audits`,
      request,
      { context: INLINE_ERRORS },
    );
  }

  cancel(auditId: string) {
    return this.http.post<void>(`${API_BASE_URL}/fairness-audits/${auditId}/cancel`, null, {
      context: INLINE_ERRORS,
    });
  }
}
