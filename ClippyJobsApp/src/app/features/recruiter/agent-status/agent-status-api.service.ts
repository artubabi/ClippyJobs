import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { map } from 'rxjs';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { AgentStatus } from './agent-status.models';

// A recheck runs in the background, so a failure must not show a toast
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class AgentStatusApiService {
  private readonly http = inject(HttpClient);

  get() {
    return this.http
      .get<{ status: AgentStatus }>(`${API_BASE_URL}/agent-status`, { context: INLINE_ERRORS })
      .pipe(map((answer) => answer.status));
  }
}
