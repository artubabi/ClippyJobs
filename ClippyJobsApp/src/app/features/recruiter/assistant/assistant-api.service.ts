import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE_URL } from '../../../core/http/backend-urls';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { ChatRequest, ChatResponse } from './assistant.models';

// The panel shows its errors itself, next to the conversation.
const INLINE_ERRORS = new HttpContext().set(NOTIFY_ON_ERROR, false);

@Injectable({ providedIn: 'root' })
export class AssistantApiService {
  private readonly http = inject(HttpClient);

  ask(request: ChatRequest) {
    return this.http.post<ChatResponse>(`${API_BASE_URL}/assistant/chat`, request, {
      context: INLINE_ERRORS,
    });
  }
}
