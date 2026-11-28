import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { DashboardComponent } from './dashboard.component';
import { Dashboard, REFRESH_INTERVAL_MS } from './dashboard.models';
import { emptyDashboard, fullDashboard } from './dashboard.testing';

describe('DashboardComponent', () => {
  let fixture: ComponentFixture<DashboardComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    vi.useFakeTimers();
    await TestBed.configureTestingModule({
      imports: [DashboardComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DashboardComponent);
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => {
    fixture.destroy();
    controller.verify();
    vi.useRealTimers();
    setVisibility('visible');
  });

  function setVisibility(state: DocumentVisibilityState) {
    Object.defineProperty(document, 'visibilityState', { value: state, configurable: true });
    document.dispatchEvent(new Event('visibilitychange'));
  }

  async function answer(dashboard: Dashboard = fullDashboard()) {
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/dashboard').flush(dashboard);
    fixture.detectChanges();
  }

  function text(selector: string) {
    return element.querySelector(selector)?.textContent?.replace(/\s+/g, ' ').trim();
  }

  function all(selector: string) {
    return [...element.querySelectorAll(selector)].map((node) =>
      node.textContent?.replace(/\s+/g, ' ').trim(),
    );
  }

  it('shows a loading hint until the first answer', () => {
    expect(text('.loading')).toBe('Loading the dashboard…');
    controller.expectOne('/api/dashboard');
  });

  describe('with data in every block', () => {
    beforeEach(() => answer());

    it('puts what needs attention first, each with a link to its page', () => {
      expect(element.querySelector('app-sheet')?.classList).toContain('attention');
      expect(text('.attention h2')).toBe('Needs your attention 3');
      const tasks = [...element.querySelectorAll('.task')];
      expect(tasks.map((task) => task.querySelector('.marker')?.textContent?.trim())).toEqual([
        '3',
        'Timed out',
        '4',
      ]);
      expect(tasks[0].textContent).toContain('wait for your decision');
      expect(tasks[0].querySelector('a')?.getAttribute('href')).toBe(
        '/recruiter/screening/runs/run-1',
      );
      expect(tasks[1].querySelector('a')?.getAttribute('href')).toBe(
        '/recruiter/screening/runs/run-2',
      );
      const links = [...tasks[2].querySelectorAll('a')].map((link) => link.getAttribute('href'));
      expect(links).toEqual([
        '/recruiter/pipeline?posting=p-1',
        '/recruiter/screening?posting=p-1',
      ]);
    });

    it('shows the pipeline counts per posting with every stage and the total', () => {
      expect(all('.pipeline thead th')).toEqual([
        'Posting',
        'New',
        'Assessed',
        'Shortlisted',
        'Interviewed',
        'Offer',
        'Rejected',
        'Total',
      ]);
      const row = element.querySelector('.pipeline tbody tr')!;
      expect(row.querySelector('th a')?.getAttribute('href')).toBe(
        '/recruiter/pipeline?posting=p-1',
      );
      expect(row.querySelector('.posting-status')?.textContent?.trim()).toBe('Published');
      expect([...row.querySelectorAll('td')].map((cell) => cell.textContent?.trim())).toEqual([
        '4',
        '6',
        '3',
        '1',
        '0',
        '2',
        '16',
      ]);
    });

    it('lists the recent runs with status, progress and cost', () => {
      const run = element.querySelector('.run')!;
      expect(run.querySelector('a')?.getAttribute('href')).toBe('/recruiter/screening/runs/run-1');
      expect(run.querySelector('.run-status')?.textContent?.trim()).toBe('Completed');
      expect(run.querySelector('.run-progress')?.textContent?.trim()).toBe('6 of 6 assessed');
      expect(run.querySelector('.run-cost')?.textContent?.trim()).toBe('0.42 USD');
    });

    it('shows the budget as a bar with the value in words', () => {
      expect(element.querySelector<HTMLElement>('.gauge-fill')?.style.width).toBe('33%');
      expect(element.querySelector('.gauge')?.getAttribute('aria-hidden')).toBe('true');
      expect(text('.budget-used')).toBe('3.25 of 10.00 USD used today (UTC)');
      expect(text('.budget .note')).toContain('Enough left for another run');
    });

    it('shows the latest audit with its verdict in words', () => {
      expect(element.querySelector('.fairness a')?.getAttribute('href')).toBe(
        '/recruiter/fairness-audits/fa-1',
      );
      expect(text('.fairness .audit-status')).toBe('Completed');
      expect(text('.fairness .verdict')).toBe('Possible bias');
    });

    it('counts the postings by status', () => {
      expect(all('.counts dt')).toEqual(['Published', 'Draft', 'Closed']);
      expect(all('.counts dd')).toEqual(['2', '1', '1']);
    });

    it('shows the ready agent with its explanation', () => {
      expect(text('.agent .chip')).toBe('Agent ready');
      expect(text('.agent .explanation')).toBe('The agent accepts screening runs.');
    });
  });

  it('says so in every block when there is no data', async () => {
    await answer(emptyDashboard());

    expect(text('.calm')).toBe('Nothing needs your attention right now.');
    expect(element.querySelector('.task')).toBeNull();
    expect(text('.pipeline .none')).toContain('No published or closed postings yet.');
    expect(text('.runs .none')).toContain('No screening runs yet.');
    expect(text('.fairness .none')).toBe('No audit yet.');
    expect(all('.counts dd')).toEqual(['0', '0', '0']);
    expect(text('.budget-used')).toBe('0.00 of 10.00 USD used today (UTC)');
  });

  it('says when the budget has no room for another run', async () => {
    await answer(emptyDashboard({ budget: { spentUsd: 9.5, dailyLimitUsd: 10, runBudgetUsd: 1 } }));

    expect(text('.budget .note')).toContain('Not enough left for another run');
  });

  it.each([
    ['Running' as const, 'Not available'],
    ['Completed' as const, 'No alarm'],
  ])('shows a %s audit without alarm as "%s"', async (status, verdict) => {
    await answer(
      fullDashboard({ fairness: { ...fullDashboard().fairness!, status, hasAlarm: false } }),
    );

    expect(text('.fairness .verdict')).toBe(verdict);
  });

  it.each([
    ['NotConfigured' as const, 'Agent not configured', 'ANTHROPIC_API_KEY'],
    ['Unreachable' as const, 'Agent unreachable', 'container is not running'],
  ])('explains why screening is unavailable when the agent is %s', async (status, chip, reason) => {
    await answer(emptyDashboard({ agent: { status } }));

    expect(text('.agent .chip')).toBe(chip);
    expect(text('.agent .explanation')).toContain('Screening is unavailable');
    expect(text('.agent .explanation')).toContain(reason);
  });

  it('refreshes every 30 seconds', async () => {
    await answer(emptyDashboard());

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS - 1);
    controller.expectNone('/api/dashboard');
    await vi.advanceTimersByTimeAsync(1);
    controller.expectOne('/api/dashboard').flush(fullDashboard());
    fixture.detectChanges();

    expect(element.querySelectorAll('.task')).toHaveLength(3);
  });

  it('pauses while the tab is hidden and refreshes at once when it is visible again', async () => {
    await answer(emptyDashboard());

    setVisibility('hidden');
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS * 3);
    controller.expectNone('/api/dashboard');

    setVisibility('visible');
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/dashboard').flush(emptyDashboard());
  });

  it('keeps the last data and shows an inline hint when a refresh fails', async () => {
    await answer(fullDashboard());

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    controller.expectOne('/api/dashboard').flush({}, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(element.querySelectorAll('.task')).toHaveLength(3);
    expect(text('.refresh-failed')).toContain('Could not refresh');

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    controller.expectOne('/api/dashboard').flush(fullDashboard());
    fixture.detectChanges();
    expect(element.querySelector('.refresh-failed')).toBeNull();
    expect(text('.updated')).toContain('Updated at');
  });

  it('offers a retry when the first load fails', async () => {
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/dashboard').flush({}, { status: 503, statusText: 'Unavailable' });
    fixture.detectChanges();

    expect(text('.failed p')).toBe('The dashboard could not be loaded.');
    element.querySelector<HTMLButtonElement>('.failed button')!.click();
    await answer();
    expect(element.querySelector('.failed')).toBeNull();
  });

  it('is translated to Polish', async () => {
    TestBed.inject(TranslocoService).setActiveLang('pl');
    await answer(emptyDashboard({ agent: { status: 'Unreachable' } }));

    expect(text('h1')).toBe('Pulpit');
    expect(text('.attention h2')).toBe('Wymaga Twojej uwagi');
    expect(text('.agent .chip')).toBe('Agent nieosiągalny');
  });
});
