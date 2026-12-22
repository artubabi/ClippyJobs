import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { ApiError } from '../../../core/http/api-error';
import { LanguageService } from '../../../core/i18n/language.service';
import { AssistantApiService } from './assistant-api.service';
import {
  ChatEntry,
  ChatError,
  ChatResponse,
  MAX_MESSAGES,
  MAX_MESSAGE_LENGTH,
  isAllowedPage,
} from './assistant.models';

const KNOWN_CODES = new Set([
  'assistant.invalid_request',
  'assistant.agent_unavailable',
  'assistant.tools_unavailable',
  'assistant.token_exchange_failed',
  'assistant.answer_withheld',
  'assistant.timeout',
  'auth.forbidden',
]);

/**
 * The conversation with the assistant (arc42 5.5). It lives only in memory, in this browser tab:
 * nothing is stored, and signing out clears it.
 */
@Injectable({ providedIn: 'root' })
export class AssistantChatService {
  private readonly api = inject(AssistantApiService);
  private readonly language = inject(LanguageService);
  private nextId = 1;
  private inFlight: Subscription | undefined;

  readonly open = signal(false);
  readonly entries = signal<ChatEntry[]>([]);
  readonly pending = signal(false);
  readonly error = signal<ChatError | undefined>(undefined);
  /** The text of a question that failed, so the panel can put it back into the input. */
  readonly failedQuestion = signal<string | undefined>(undefined);
  readonly empty = computed(() => this.entries().length === 0);

  constructor() {
    const auth = inject(AuthService);
    // Sign-out (also by token expiry) is the change from signed in to signed out.
    let signedIn = auth.isAuthenticated();
    effect(() => {
      const now = auth.isAuthenticated();
      if (signedIn && !now) {
        this.clear();
        this.open.set(false);
      }
      signedIn = now;
    });
  }

  /** Sends one question. Ignored while another one runs, so requests never overlap. */
  ask(question: string) {
    const content = question.trim().slice(0, MAX_MESSAGE_LENGTH);
    if (!content || this.pending()) {
      return false;
    }
    this.error.set(undefined);
    this.failedQuestion.set(undefined);
    this.entries.update((entries) => [...entries, this.entry('user', content)]);
    this.pending.set(true);
    // An answer that stopped at a limit before any text has no content; the API refuses empty messages.
    const messages = this.entries()
      .filter((entry) => entry.content.trim() !== '')
      .slice(-MAX_MESSAGES)
      .map(({ role, content: text }) => ({ role, content: text.slice(0, MAX_MESSAGE_LENGTH) }));
    // The history must start with a question, as the API expects it to end with one.
    while (messages.length > 0 && messages[0].role !== 'user') {
      messages.shift();
    }
    this.inFlight = this.api.ask({ messages, language: this.language.active() }).subscribe({
      next: (response) => this.answered(response),
      error: (error: unknown) => this.failed(error),
    });
    return true;
  }

  /** Also cancels a question in flight, so its answer can never land in a later conversation. */
  clear() {
    this.inFlight?.unsubscribe();
    this.inFlight = undefined;
    this.pending.set(false);
    this.entries.set([]);
    this.error.set(undefined);
    this.failedQuestion.set(undefined);
  }

  private answered(response: ChatResponse) {
    const sources = response.sources.filter(
      (source) => source.kind === 'doc' || isAllowedPage(source.target),
    );
    this.entries.update((entries) => [
      ...entries,
      { ...this.entry('assistant', response.answer), sources, limit: response.limit },
    ]);
    this.pending.set(false);
  }

  /** The question that failed leaves the history, so the next request does not resend it. */
  private failed(error: unknown) {
    this.failedQuestion.set(this.entries().at(-1)?.content);
    this.entries.update((entries) => entries.slice(0, -1));
    this.pending.set(false);
    this.error.set(describe(error));
  }

  private entry(role: ChatEntry['role'], content: string): ChatEntry {
    return { id: this.nextId++, role, content, sources: [], limit: null };
  }
}

function describe(error: unknown): ChatError {
  const apiError = error instanceof ApiError ? error : undefined;
  const code = apiError?.code;
  if (apiError?.status === 429) {
    const seconds = apiError.retryAfterSeconds;
    return seconds
      ? { key: 'assistant.errors.rateLimitedFor', params: { seconds }, showAgentStatus: false }
      : { key: 'assistant.errors.rateLimited', params: {}, showAgentStatus: false };
  }
  if (code && KNOWN_CODES.has(code)) {
    return {
      key: `errors.${code}`,
      params: {},
      showAgentStatus: code === 'assistant.agent_unavailable',
    };
  }
  return { key: 'assistant.errors.unexpected', params: {}, showAgentStatus: false };
}
