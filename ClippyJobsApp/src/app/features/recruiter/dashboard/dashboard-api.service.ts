import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { map } from 'rxjs';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { Dashboard } from './dashboard.models';

// Reads are shown with an inline message instead of a toast, so a failed refresh does not spam
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class DashboardApiService {
  private readonly http = inject(HttpClient);

  get() {
    return this.http.get<Dashboard>(`${API_BASE_URL}/dashboard`, { context: INLINE_ERRORS });
  }

  agentStatus() {
    return this.get().pipe(map((dashboard) => dashboard.agent.status));
  }
}
