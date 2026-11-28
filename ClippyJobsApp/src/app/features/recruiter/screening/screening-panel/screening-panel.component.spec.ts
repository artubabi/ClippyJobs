import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { AgentStatus } from '../../dashboard/dashboard.models';
import { emptyDashboard } from '../../dashboard/dashboard.testing';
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
    for (const request of controller.match('/api/dashboard')) {
      request.flush(emptyDashboard({ agent: { status } }));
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
    controller.expectOne('/api/dashboard').flush({}, { status: 500, statusText: 'Server Error' });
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
});
