import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { EligibleCount, ScreeningRun, ScreeningRunSummary } from './screening.models';

// Reads are shown with an inline message and a retry instead of a toast
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class ScreeningApiService {
  private readonly http = inject(HttpClient);

  eligibleCount(postingId: string) {
    return this.http.get<EligibleCount>(
      `${API_BASE_URL}/job-postings/${postingId}/screening-eligible-count`,
      { context: INLINE_ERRORS },
    );
  }

  history(postingId: string) {
    return this.http.get<ScreeningRunSummary[]>(
      `${API_BASE_URL}/job-postings/${postingId}/screening-runs`,
      { context: INLINE_ERRORS },
    );
  }

  start(postingId: string, count: number) {
    return this.http.post<{ runId: string }>(
      `${API_BASE_URL}/job-postings/${postingId}/screening-runs`,
      { count },
    );
  }

  run(runId: string) {
    return this.http.get<ScreeningRun>(`${API_BASE_URL}/screening-runs/${runId}`, {
      context: INLINE_ERRORS,
    });
  }

  acceptShortlist(proposalId: string, applicationIds: string[]) {
    return this.http.post<void>(`${API_BASE_URL}/shortlist-proposals/${proposalId}/accept`, {
      applicationIds,
    });
  }

  dismissShortlist(proposalId: string, reason: string) {
    return this.http.post<void>(`${API_BASE_URL}/shortlist-proposals/${proposalId}/dismiss`, {
      reason,
    });
  }
}
