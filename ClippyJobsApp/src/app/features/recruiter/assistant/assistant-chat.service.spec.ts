import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { AuthService, TOKEN_STORAGE_KEY } from '../../../core/auth/auth.service';
import { fakeToken, secondsFromNow } from '../../../../testing/fake-token';
import { errorInterceptor } from '../../../core/http/error.interceptor';
import { LanguageService } from '../../../core/i18n/language.service';
import { NotificationService } from '../../../core/notifications/notification.service';
import { AssistantChatService } from './assistant-chat.service';
import { ChatResponse } from './assistant.models';

const URL = '/api/assistant/chat';
const ANSWER: ChatResponse = {
  answer: 'Two applications wait.',
  sources: [
    { kind: 'page', label: 'Screening', target: '/recruiter/screening' },
    { kind: 'page', label: 'Evil', target: 'https://attacker.example' },
    { kind: 'doc', label: '8.4.4', target: 'docs/arc42/08-crosscutting-concepts.md' },
  ],
  limit: null,
};

function signIn() {
  sessionStorage.setItem(
    TOKEN_STORAGE_KEY,
    fakeToken({ exp: secondsFromNow(3600), role: 'Recruiter' }),
  );
}

describe('AssistantChatService', () => {
  afterEach(() => sessionStorage.clear());

  function setup() {
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    });
    TestBed.inject(LanguageService);
    return {
      chat: TestBed.inject(AssistantChatService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  it('sends the conversation with the UI language and keeps the answer with its allowed sources', () => {
    const { chat, http } = setup();
    TestBed.inject(TranslocoService).setActiveLang('pl');

    expect(chat.ask('  How many wait?  ')).toBe(true);
    const request = http.expectOne(URL);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({
      messages: [{ role: 'user', content: 'How many wait?' }],
      language: 'pl',
    });
    expect(chat.pending()).toBe(true);
    request.flush(ANSWER);

    expect(chat.pending()).toBe(false);
    const [question, answer] = chat.entries();
    expect(question).toMatchObject({ role: 'user', content: 'How many wait?' });
    expect(answer).toMatchObject({ role: 'assistant', content: 'Two applications wait.' });
    expect(answer.sources.map((source) => source.target)).toEqual([
      '/recruiter/screening',
      'docs/arc42/08-crosscutting-concepts.md',
    ]);

    chat.ask('And why?');
    expect(http.expectOne(URL).request.body.messages).toEqual([
      { role: 'user', content: 'How many wait?' },
      { role: 'assistant', content: 'Two applications wait.' },
      { role: 'user', content: 'And why?' },
    ]);
  });

  it('never overlaps requests and ignores empty questions', () => {
    const { chat, http } = setup();

    expect(chat.ask('   ')).toBe(false);
    expect(chat.ask('First')).toBe(true);
    expect(chat.ask('Second')).toBe(false);

    http.expectOne(URL);
    http.verify();
  });

  it('sends at most the last twenty messages, starting with a question', () => {
    const { chat, http } = setup();
    for (let index = 0; index < 11; index++) {
      chat.ask(`Question ${index}`);
      http.expectOne(URL).flush({ ...ANSWER, sources: [] });
    }

    chat.ask('Last');

    const messages = http.expectOne(URL).request.body.messages as { role: string }[];
    expect(messages.length).toBeLessThanOrEqual(20);
    expect(messages[0].role).toBe('user');
    expect(messages.at(-1)).toEqual({ role: 'user', content: 'Last' });
  });

  it.each([
    [
      429,
      { code: 'rate_limit.exceeded' },
      { 'Retry-After': '75' },
      'assistant.errors.rateLimitedFor',
    ],
    [429, { code: 'rate_limit.exceeded' }, {}, 'assistant.errors.rateLimited'],
    [502, { code: 'assistant.agent_unavailable' }, {}, 'errors.assistant.agent_unavailable'],
    [502, { code: 'assistant.tools_unavailable' }, {}, 'errors.assistant.tools_unavailable'],
    [
      502,
      { code: 'assistant.token_exchange_failed' },
      {},
      'errors.assistant.token_exchange_failed',
    ],
    [502, { code: 'assistant.answer_withheld' }, {}, 'errors.assistant.answer_withheld'],
    [504, { code: 'assistant.timeout' }, {}, 'errors.assistant.timeout'],
    [422, { code: 'assistant.invalid_request' }, {}, 'errors.assistant.invalid_request'],
    [500, { code: 'unexpected_error' }, {}, 'assistant.errors.unexpected'],
  ])(
    'maps a %i with %j to its message without a toast',
    (status, body, headers: Record<string, string>, key) => {
      const { chat, http } = setup();

      chat.ask('Why?');
      http.expectOne(URL).flush(body, { status, statusText: 'Error', headers });

      expect(chat.error()?.key).toBe(key);
      expect(chat.error()?.showAgentStatus).toBe(key === 'errors.assistant.agent_unavailable');
      if (key === 'assistant.errors.rateLimitedFor') {
        expect(chat.error()?.params).toEqual({ seconds: 75 });
      }
      expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
    },
  );

  it('takes a failed question out of the history and offers it again', () => {
    const { chat, http } = setup();

    chat.ask('Lost question');
    http.expectOne(URL).flush({ code: 'assistant.timeout' }, { status: 504, statusText: 'Error' });

    expect(chat.entries()).toEqual([]);
    expect(chat.failedQuestion()).toBe('Lost question');
    expect(chat.pending()).toBe(false);
    chat.ask('Next');
    expect(http.expectOne(URL).request.body.messages).toEqual([{ role: 'user', content: 'Next' }]);
    expect(chat.error()).toBeUndefined();
  });

  it('sends no empty answer back, so a limit without text does not break the next question', () => {
    const { chat, http } = setup();
    chat.ask('Everything at once?');
    http.expectOne(URL).flush({ answer: '', sources: [], limit: 'budget' });
    expect(chat.entries().map((entry) => entry.content)).toEqual(['Everything at once?', '']);

    chat.ask('Only the first posting?');

    expect(http.expectOne(URL).request.body.messages).toEqual([
      { role: 'user', content: 'Everything at once?' },
      { role: 'user', content: 'Only the first posting?' },
    ]);
  });

  it('cancels a question in flight on sign-out and never shows its answer later', () => {
    signIn();
    const { chat, http } = setup();
    chat.ask('Who applied?');
    const request = http.expectOne(URL);

    TestBed.inject(AuthService).logout();
    TestBed.tick();

    expect(request.cancelled).toBe(true);
    expect(chat.pending()).toBe(false);
    expect(chat.entries()).toEqual([]);
    expect(chat.ask('Next recruiter asks')).toBe(true);
    http.expectOne(URL);
  });

  it('forgets the conversation and closes the panel on sign-out', () => {
    signIn();
    const { chat, http } = setup();
    chat.open.set(true);
    chat.ask('Something');
    http.expectOne(URL).flush(ANSWER);
    expect(chat.entries().length).toBe(2);

    TestBed.inject(AuthService).logout();
    TestBed.tick();

    expect(chat.entries()).toEqual([]);
    expect(chat.open()).toBe(false);
  });
});
