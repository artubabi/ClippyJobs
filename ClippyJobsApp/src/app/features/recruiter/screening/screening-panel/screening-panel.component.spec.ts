import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { AGENT_STATUS_REFRESH_MS, AgentStatus } from '../../agent-status/agent-status.models';
import { testRunSummary } from '../screening.testing';
import { ScreeningPanelComponent } from './screening-panel.component';

describe('ScreeningPanelComponent', () => {
  let fixture: ComponentFixture<ScreeningPanelComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ScreeningPanelComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ScreeningPanelComponent);
    fixture.componentRef.setInput('postingId', 'p-1');
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  function flushAgent(status: AgentStatus = 'Ready') {
    for (const request of controller.match('/api/agent-status')) {
      request.flush({ status });
    }
  }

  async function load(
    eligible = { count: 3, maxPerRun: 50 },
    history = [testRunSummary()],
    agent: AgentStatus = 'Ready',
  ) {
    controller.expectOne('/api/job-postings/p-1/screening-eligible-count').flush(eligible);
    controller.expectOne('/api/job-postings/p-1/screening-runs').flush(history);
    flushAgent(agent);
    await fixture.whenStable();
  }

  function startButton() {
    return element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
  }

  function input() {
    return element.querySelector<HTMLInputElement>('#screening-count')!;
  }

  async function type(value: string) {
    input().value = value;
    input().dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  async function submit() {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  it('shows the eligible count and offers all waiting applications by default', async () => {
    await load();

    expect(element.querySelector('.waiting')?.textContent).toContain('3');
    expect(input().value).toBe('3');
    expect(input().getAttribute('max')).toBe('3');
  });

  it('caps the number at the per-run maximum', async () => {
    await load({ count: 80, maxPerRun: 50 });

    expect(input().getAttribute('max')).toBe('50');
    expect(input().value).toBe('50');
  });

  it('refuses a count above the limit without calling the API', async () => {
    await load();

    await type('4');
    await submit();

    expect(element.querySelector('.field-error')?.textContent).toContain('1 to 3');
    controller.expectNone('/api/job-postings/p-1/screening-runs');
  });

  it.each(['0', '1.5', ''])('refuses the count "%s"', async (value) => {
    await load();

    await type(value);
    await submit();

    expect(element.querySelector('.field-error')).not.toBeNull();
    controller.expectNone((request) => request.method === 'POST');
  });

  it('starts the run and opens its page', async () => {
    await load();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    await type('2');
    await submit();

    const request = controller.expectOne((candidate) => candidate.method === 'POST');
    expect(request.request.body).toEqual({ count: 2 });
    request.flush({ runId: 'run-9' }, { status: 202, statusText: 'Accepted' });
    await fixture.whenStable();
    expect(navigate).toHaveBeenCalledWith('/recruiter/screening/runs/run-9');
  });

  it('reloads the numbers after a failed start', async () => {
    await load();

    await submit();
    controller
      .expectOne((candidate) => candidate.method === 'POST')
      .flush({ code: 'screening.agent_unavailable' }, { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();

    controller
      .expectOne('/api/job-postings/p-1/screening-eligible-count')
      .flush({ count: 3, maxPerRun: 50 });
    controller.expectOne('/api/job-postings/p-1/screening-runs').flush([]);
    flushAgent();
    await fixture.whenStable();
    expect(element.querySelector('button[type="submit"]')).not.toBeNull();
  });

  it('shows the ready agent next to Start without an explanation', async () => {
    await load();

    expect(startButton().disabled).toBe(false);
    expect(element.querySelector('app-agent-status-chip .chip')?.textContent?.trim()).toBe(
      'Agent ready',
    );
    expect(element.querySelector('app-agent-status-chip .explanation')).toBeNull();
  });

  it.each([
    ['NotConfigured' as const, 'Agent not configured', 'ANTHROPIC_API_KEY'],
    ['Unreachable' as const, 'Agent unreachable', 'container is not running'],
  ])('disables Start with the reason when the agent is %s', async (status, chip, reason) => {
    await load(undefined, undefined, status);

    expect(startButton().disabled).toBe(true);
    expect(startButton().getAttribute('aria-describedby')).toBe('screening-agent-status');
    const explanation = element.querySelector('#screening-agent-status');
    expect(explanation?.querySelector('.chip')?.textContent?.trim()).toBe(chip);
    expect(explanation?.querySelector('.explanation')?.textContent).toContain(reason);

    await submit();
    controller.expectNone((request) => request.method === 'POST');
  });

  it('keeps Start enabled when the agent status cannot be read', async () => {
    controller
      .expectOne('/api/job-postings/p-1/screening-eligible-count')
      .flush({ count: 3, maxPerRun: 50 });
    controller.expectOne('/api/job-postings/p-1/screening-runs').flush([]);
    controller
      .expectOne('/api/agent-status')
      .flush({}, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(startButton().disabled).toBe(false);
    expect(element.querySelector('app-agent-status-chip')).toBeNull();
  });

  it('shows a hint instead of the form when nothing is waiting', async () => {
    await load({ count: 0, maxPerRun: 50 });

    expect(element.querySelector('form')).toBeNull();
    expect(element.querySelector('.none')?.textContent).toContain('No new applications');
  });

  it('lists earlier runs with status, progress and a link to each', async () => {
    await load();

    const run = element.querySelector('.run')!;
    expect(run.querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(run.querySelector('.progress')?.textContent?.trim()).toBe('2 of 2 assessed');
    expect(run.querySelector('a')?.getAttribute('href')).toBe('/recruiter/screening/runs/run-1');
  });

  it('offers a retry when loading fails', async () => {
    controller
      .expectOne('/api/job-postings/p-1/screening-eligible-count')
      .flush({}, { status: 500, statusText: 'Server Error' });
    // The first error cancels the parallel request
    controller.match('/api/job-postings/p-1/screening-runs');
    flushAgent();
    await fixture.whenStable();

    expect(element.querySelector('.failed')).not.toBeNull();
    element.querySelector<HTMLButtonElement>('.failed button')!.click();
    await fixture.whenStable();
    await load();
    expect(element.querySelector('form')).not.toBeNull();
  });

  describe('agent status recheck', () => {
    function setVisibility(state: DocumentVisibilityState) {
      Object.defineProperty(document, 'visibilityState', { value: state, configurable: true });
      document.dispatchEvent(new Event('visibilitychange'));
    }

    beforeEach(async () => {
      // The interval starts with the component, so the panel is created again under fake timers.
      await load();
      fixture.destroy();
      vi.useFakeTimers();
      fixture = TestBed.createComponent(ScreeningPanelComponent);
      fixture.componentRef.setInput('postingId', 'p-1');
      element = fixture.nativeElement as HTMLElement;
      await settle();
    });

    afterEach(() => {
      fixture.destroy();
      vi.useRealTimers();
      setVisibility('visible');
    });

    // whenStable waits for timers, which do not run by themselves under fake timers
    async function tick(ms: number) {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    }

    function settle() {
      return tick(0);
    }

    async function open(agent: AgentStatus = 'Ready') {
      controller
        .expectOne('/api/job-postings/p-1/screening-eligible-count')
        .flush({ count: 3, maxPerRun: 50 });
      controller.expectOne('/api/job-postings/p-1/screening-runs').flush([]);
      controller.expectOne('/api/agent-status').flush({ status: agent });
      await settle();
    }

    it('enables Start once a recheck finds the agent ready again', async () => {
      await open('Unreachable');
      expect(startButton().disabled).toBe(true);

      await tick(AGENT_STATUS_REFRESH_MS - 1);
      controller.expectNone('/api/agent-status');
      await tick(1);
      controller.expectOne('/api/agent-status').flush({ status: 'Ready' });
      await settle();

      expect(startButton().disabled).toBe(false);
      expect(element.querySelector('app-agent-status-chip .chip')?.textContent?.trim()).toBe(
        'Agent ready',
      );
    });

    it('disables Start when a recheck finds the agent gone', async () => {
      await open();

      await tick(AGENT_STATUS_REFRESH_MS);
      controller.expectOne('/api/agent-status').flush({ status: 'NotConfigured' });
      await settle();

      expect(startButton().disabled).toBe(true);
    });

    it('never sends a second request while one is still open', async () => {
      await open();

      await tick(AGENT_STATUS_REFRESH_MS);
      const pending = controller.expectOne('/api/agent-status');
      await tick(AGENT_STATUS_REFRESH_MS * 2);
      controller.expectNone('/api/agent-status');
      pending.flush({ status: 'Ready' });
    });

    it('pauses while the tab is hidden and rechecks at once when it is visible again', async () => {
      await open('Unreachable');

      setVisibility('hidden');
      await tick(AGENT_STATUS_REFRESH_MS * 3);
      controller.expectNone('/api/agent-status');

      setVisibility('visible');
      await tick(0);
      controller.expectOne('/api/agent-status').flush({ status: 'Ready' });
      await settle();
      expect(startButton().disabled).toBe(false);
    });

    it('enables Start again when a recheck cannot read the status', async () => {
      await open('Unreachable');

      await tick(AGENT_STATUS_REFRESH_MS);
      controller
        .expectOne('/api/agent-status')
        .flush({}, { status: 500, statusText: 'Server Error' });
      await settle();

      expect(startButton().disabled).toBe(false);
      expect(element.querySelector('app-agent-status-chip')).toBeNull();
    });

    it('stops rechecking when the panel is destroyed', async () => {
      await open();

      fixture.destroy();
      await vi.advanceTimersByTimeAsync(AGENT_STATUS_REFRESH_MS * 2);

      controller.expectNone('/api/agent-status');
    });
  });
});
