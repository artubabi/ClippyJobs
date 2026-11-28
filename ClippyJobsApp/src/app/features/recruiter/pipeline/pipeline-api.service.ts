import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { ApplicationDetail, PipelineItem, PipelineStage } from './pipeline.models';

const APPLICATIONS_URL = `${API_BASE_URL}/applications`;

// Reads are shown with an inline message and a retry instead of a toast
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class PipelineApiService {
  private readonly http = inject(HttpClient);

  listByPosting(postingId: string) {
    return this.http.get<PipelineItem[]>(`${API_BASE_URL}/job-postings/${postingId}/applications`, {
      context: INLINE_ERRORS,
    });
  }

  get(id: string) {
    return this.http.get<ApplicationDetail>(`${APPLICATIONS_URL}/${id}`, {
      context: INLINE_ERRORS,
    });
  }

  cv(id: string) {
    return this.http.get(`${APPLICATIONS_URL}/${id}/cv`, {
      responseType: 'blob',
      context: INLINE_ERRORS,
    });
  }

  shortlist(id: string) {
    return this.http.post<void>(`${APPLICATIONS_URL}/${id}/shortlist`, null);
  }

  move(id: string, stage: PipelineStage) {
    return this.http.post<void>(`${APPLICATIONS_URL}/${id}/move`, { stage });
  }

  reject(id: string, reason: string) {
    return this.http.post<void>(`${APPLICATIONS_URL}/${id}/reject`, { reason });
  }

  unshortlist(id: string, reason: string | null) {
    return this.http.post<void>(`${APPLICATIONS_URL}/${id}/unshortlist`, { reason });
  }
}
