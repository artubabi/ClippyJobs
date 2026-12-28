import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { errorInterceptor } from '../../../../core/http/error.interceptor';
import { LanguageService } from '../../../../core/i18n/language.service';
import { ChatResponse } from '../assistant.models';
import { AssistantPanelComponent } from './assistant-panel.component';

const URL = '/api/assistant/chat';
const POSTING = '6f1c2b9e-3d4a-4f5b-8c7d-1e2f3a4b5c6d';

describe('AssistantPanelComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [AssistantPanelComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    TestBed.inject(LanguageService);
    const fixture = TestBed.createComponent(AssistantPanelComponent);
    const closed = vi.fn();
    fixture.componentInstance.closed.subscribe(closed);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const http = TestBed.inject(HttpTestingController);
    const textarea = () => element.querySelector<HTMLTextAreaElement>('textarea')!;
    const type = async (value: string) => {
      textarea().value = value;
      textarea().dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };
    const pressEnter = async (shiftKey = false) => {
      textarea().dispatchEvent(
        new KeyboardEvent('keydown', { key: 'Enter', shiftKey, cancelable: true }),
      );
      await fixture.whenStable();
    };
    const answer = async (response: Partial<ChatResponse>) => {
      http.expectOne(URL).flush({ answer: 'Done.', sources: [], limit: null, ...response });
      await fixture.whenStable();
    };
    return { fixture, element, http, textarea, type, pressEnter, answer, closed };
  }

  it('is a labelled region with the advice notice, a live log and a labelled input with focus', async () => {
    const { element, textarea } = await render();

    const region = element.querySelector('section')!;
    expect(region.getAttribute('aria-labelledby')).toBe('assistant-title');
    expect(element.querySelector('h2')?.textContent?.trim()).toBe('Assistant');
    expect(element.querySelector('.notice')?.textContent).toContain('only advises');
    expect(element.querySelector('.notice')?.textContent).toContain('only in this browser tab');
    const log = element.querySelector('.conversation')!;
    expect(log.getAttribute('role')).toBe('log');
    expect(log.getAttribute('aria-live')).toBe('polite');
    expect(element.querySelector('label[for="assistant-question"]')?.textContent).toBe(
      'Your question',
    );
    expect(document.activeElement).toBe(textarea());
  });

  it('asks with Enter, keeps Shift+Enter for a new line and shows the answer', async () => {
    const { element, http, type, pressEnter, answer } = await render();

    await type('How many applications wait?');
    await pressEnter(true);
    http.expectNone(URL);
    await pressEnter();

    expect(element.querySelector('.question')?.textContent).toContain(
      'How many applications wait?',
    );
    await answer({ answer: 'Two applications wait.' });
    expect(element.querySelector('.answer-text')?.textContent).toBe('Two applications wait.');
    expect(element.querySelector('textarea')?.value).toBe('');
  });

  it('shows the typing state and disables the input while the question runs', async () => {
    const { element, type, pressEnter, answer, textarea } = await render();
    await type('Status?');

    await pressEnter();

    expect(element.querySelector('.typing')?.getAttribute('role')).toBe('status');
    expect(element.querySelector('.typing')?.textContent?.trim()).toBe('Looking it up…');
    expect(textarea().disabled).toBe(true);
    expect(element.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);
    expect(
      Array.from(element.querySelectorAll<HTMLButtonElement>('.example')).every((b) => b.disabled),
    ).toBe(true);
    await answer({});
    expect(element.querySelector('.typing')).toBeNull();
    expect(textarea().disabled).toBe(false);
  });

  it('gives the input the focus back only when the focus was in the panel', async () => {
    const { fixture, element, http, type, pressEnter, textarea } = await render();
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    try {
      await type('First?');
      await pressEnter();
      http.expectOne(URL).flush({ answer: 'One.', sources: [], limit: null });
      await fixture.whenStable();
      await Promise.resolve();
      expect(document.activeElement).toBe(textarea());

      await type('Second?');
      await pressEnter();
      outside.focus();
      http.expectOne(URL).flush({ answer: 'Two.', sources: [], limit: null });
      await fixture.whenStable();
      await Promise.resolve();

      expect(document.activeElement).toBe(outside);
      expect(element.querySelectorAll('.answer')).toHaveLength(2);
    } finally {
      outside.remove();
    }
  });

  it('offers example questions per area and sends one in the language of the UI', async () => {
    const { fixture, element, http } = await render();
    TestBed.inject(TranslocoService).setActiveLang('pl');
    await fixture.whenStable();

    const groups = Array.from(element.querySelectorAll('.example-group h3')).map((h) =>
      h.textContent?.trim(),
    );
    expect(groups).toHaveLength(5);
    expect(element.querySelector('details')?.open).toBe(true);
    element.querySelector<HTMLButtonElement>('.example')!.click();

    const body = http.expectOne(URL).request.body;
    expect(body.language).toBe('pl');
    expect(body.messages[0].content).toBe('Co oznacza etap „Ocenione”?');
  });

  it('shows pages as links in the app and documentation as citations', async () => {
    const { element, type, pressEnter, answer } = await render();
    await type('Where?');
    await pressEnter();

    await answer({
      sources: [
        { kind: 'page', label: 'Pipeline', target: `/recruiter/pipeline?posting=${POSTING}` },
        { kind: 'page', label: 'Elsewhere', target: 'https://attacker.example' },
        { kind: 'doc', label: '8.4.3 Human Approval', target: 'docs/arc42/08.md#843' },
      ],
    });

    const links = Array.from(element.querySelectorAll<HTMLAnchorElement>('.sources a'));
    expect(links.map((link) => [link.textContent, link.getAttribute('href')])).toEqual([
      ['Pipeline', `/recruiter/pipeline?posting=${POSTING}`],
    ]);
    expect(element.querySelector('.sources cite')?.textContent).toBe('8.4.3 Human Approval');
    expect(element.querySelector('.sources .path')?.textContent).toBe('docs/arc42/08.md#843');
    expect(element.textContent).not.toContain('Elsewhere');
  });

  it('renders agent text as text, never as HTML', async () => {
    const { element, type, pressEnter, answer } = await render();
    await type('<b>bold</b>');
    await pressEnter();

    await answer({
      answer: '<img src=x onerror="alert(1)"><script>alert(2)</script>',
      sources: [{ kind: 'doc', label: '<i>label</i>', target: 'README.md' }],
    });

    expect(element.querySelector('img, script, b, i')).toBeNull();
    expect(element.querySelector('.answer-text')?.textContent).toContain('<img src=x');
    expect(element.querySelector('.question')?.textContent).toContain('<b>bold</b>');
  });

  it('says when an answer stopped at a limit', async () => {
    const { element, type, pressEnter, answer } = await render();
    await type('Everything?');
    await pressEnter();

    await answer({ answer: '', limit: 'turns' });

    expect(element.querySelector('.answer-text')?.textContent).toContain('found no answer');
    expect(element.querySelector('.limit')?.textContent).toContain('step limit');
  });

  it('shows a rate limit with the wait and puts the question back into the input', async () => {
    const { fixture, element, http, type, pressEnter, textarea } = await render();
    await type('Again?');
    await pressEnter();

    http
      .expectOne(URL)
      .flush(
        { code: 'rate_limit.exceeded' },
        { status: 429, statusText: 'Too Many Requests', headers: { 'Retry-After': '42' } },
      );
    await fixture.whenStable();

    const alert = element.querySelector('[role="alert"]')!;
    expect(alert.textContent).toContain('Ask again in 42 seconds.');
    expect(textarea().value).toBe('Again?');
    expect(element.querySelector('.question')).toBeNull();
  });

  it('points to the agent status when the agent is unavailable', async () => {
    const { fixture, element, http, type, pressEnter } = await render();
    await type('Status?');
    await pressEnter();

    http
      .expectOne(URL)
      .flush({ code: 'assistant.agent_unavailable' }, { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();

    const alert = element.querySelector('[role="alert"]')!;
    expect(alert.textContent).toContain('the agent cannot work right now');
    expect(alert.querySelector('a')?.getAttribute('href')).toBe('/recruiter');
  });

  it('shows the timeout message', async () => {
    const { fixture, element, http, type, pressEnter } = await render();
    await type('Slow?');
    await pressEnter();

    http
      .expectOne(URL)
      .flush({ code: 'assistant.timeout' }, { status: 504, statusText: 'Gateway Timeout' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('took too long');
  });

  it('closes with the close button and the Escape key', async () => {
    const { element, closed } = await render();

    element.querySelector<HTMLButtonElement>('.close')!.click();
    element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(closed).toHaveBeenCalledTimes(2);
    expect(element.querySelector('.close')?.getAttribute('aria-label')).toBe('Close the assistant');
  });

  it('starts a new conversation', async () => {
    const { fixture, element, type, pressEnter, answer } = await render();
    await type('Hello?');
    await pressEnter();
    await answer({});

    element.querySelector<HTMLButtonElement>('.buttons .secondary')!.click();
    await fixture.whenStable();

    expect(element.querySelector('.question, .answer')).toBeNull();
  });
});
