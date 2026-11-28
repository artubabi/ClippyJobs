import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../core/http/notify-on-error';
import {
  ApplicationReceipt,
  CvOption,
  PublicPosting,
  PublicPostingSummary,
} from './careers.models';

const PUBLIC_URL = `${API_BASE_URL}/public`;

@Injectable({ providedIn: 'root' })
export class CareersApiService {
  private readonly http = inject(HttpClient);

  listPostings() {
    return this.http.get<PublicPostingSummary[]>(`${PUBLIC_URL}/job-postings`, this.options());
  }

  getPosting(id: string) {
    return this.http.get<PublicPosting>(`${PUBLIC_URL}/job-postings/${id}`, this.options());
  }

  listCvs(postingId: string) {
    return this.http.get<CvOption[]>(`${PUBLIC_URL}/cvs`, {
      ...this.options(),
      params: { jobPostingId: postingId },
    });
  }

  apply(postingId: string, cvName: string) {
    return this.http.post<ApplicationReceipt>(
      `${PUBLIC_URL}/job-postings/${postingId}/applications`,
      { cvName },
      this.options(),
    );
  }

  private options() {
    return { context: new HttpContext().set(NOTIFY_ON_ERROR, false) };
  }
}
