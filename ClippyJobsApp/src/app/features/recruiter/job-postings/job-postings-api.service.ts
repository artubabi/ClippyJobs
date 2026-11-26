import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import {
  JobPosting,
  JobPostingInput,
  JobPostingStatus,
  JobPostingSummary,
  RequirementInput,
} from './job-posting.models';

const JOB_POSTINGS_URL = `${API_BASE_URL}/job-postings`;

@Injectable({ providedIn: 'root' })
export class JobPostingsApiService {
  private readonly http = inject(HttpClient);

  list(status?: JobPostingStatus) {
    const params = status ? new HttpParams().set('status', status) : undefined;
    return this.http.get<JobPostingSummary[]>(JOB_POSTINGS_URL, { params });
  }

  get(id: string) {
    return this.http.get<JobPosting>(`${JOB_POSTINGS_URL}/${id}`);
  }

  create(input: JobPostingInput) {
    return this.http.post<JobPosting>(JOB_POSTINGS_URL, input);
  }

  update(id: string, input: JobPostingInput) {
    return this.http.put<JobPosting>(`${JOB_POSTINGS_URL}/${id}`, input);
  }

  addRequirement(id: string, input: RequirementInput) {
    return this.http.post<JobPosting>(`${JOB_POSTINGS_URL}/${id}/requirements`, input);
  }

  removeRequirement(id: string, requirementId: string) {
    return this.http.delete<JobPosting>(`${JOB_POSTINGS_URL}/${id}/requirements/${requirementId}`);
  }

  publish(id: string) {
    return this.http.post<JobPosting>(`${JOB_POSTINGS_URL}/${id}/publish`, null);
  }

  close(id: string) {
    return this.http.post<JobPosting>(`${JOB_POSTINGS_URL}/${id}/close`, null);
  }
}
