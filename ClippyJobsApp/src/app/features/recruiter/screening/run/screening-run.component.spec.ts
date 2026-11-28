import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testAssessment, testProposal, testRun } from '../screening.testing';
import { ScreeningRunComponent } from './screening-run.component';

describe('ScreeningRunComponent', () => {
  let fixture: ComponentFixture<ScreeningRunComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    vi.useFakeTimers();
    await TestBed.configureTestingModule({
      imports: [ScreeningRunComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ScreeningRunComponent);
    fixture.componentRef.setInput('runId', 'run-1');
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => {
    controller.verify();
    vi.useRealTimers();
  });

  async function answer(run = testRun()) {
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/screening-runs/run-1').flush(run);
    fixture.detectChanges();
  }

  it('shows status, progress, turns and cost', async () => {
    await answer(testRun({ assessedCount: 1, totalCount: 4, turns: 12, costUsd: 0.4 }));

    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(element.querySelector('label[for="run-progress"]')?.textContent).toContain(
      'Assessed 1 of 4 CVs',
    );
    expect(element.querySelector('progress')?.value).toBe(1);
    expect(element.querySelector('progress')?.max).toBe(4);
    const meta = element.querySelector('.meta')?.textContent ?? '';
    expect(meta).toContain('12 of 40');
    expect(meta).toContain('0.40 of 1.00 USD');
  });

  it('polls every 3 seconds while the run is active and stops at a final status', async () => {
    await answer(testRun({ status: 'Running' }));
    expect(element.querySelector('.live')?.textContent).toContain('Updating');

    await vi.advanceTimersByTimeAsync(2999);
    controller.expectNone('/api/screening-runs/run-1');
    await vi.advanceTimersByTimeAsync(1);
    controller.expectOne('/api/screening-runs/run-1').flush(testRun({ status: 'Running' }));
    fixture.detectChanges();

    await vi.advanceTimersByTimeAsync(3000);
    controller.expectOne('/api/screening-runs/run-1').flush(testRun({ status: 'Completed' }));
    fixture.detectChanges();
    expect(element.querySelector('.live')?.textContent?.trim()).toBe('');

    await vi.advanceTimersByTimeAsync(10000);
    controller.expectNone('/api/screening-runs/run-1');
  });

  it('links each assessment to its application in the pipeline', async () => {
    await answer();

    const link = element.querySelector<HTMLAnchorElement>('app-assessment-card a.open')!;
    expect(link.getAttribute('href')).toBe('/recruiter/pipeline?posting=p-1&application=a-1');
    expect(link.textContent).toContain('K7M2Q9X4VB');
  });

  it('does not poll a run that is already final', async () => {
    await answer(testRun({ status: 'Failed', error: 'The model refused' }));

    await vi.advanceTimersByTimeAsync(10000);
    controller.expectNone('/api/screening-runs/run-1');
    expect(element.querySelector('.notice')?.textContent).toContain('failed');
    expect(element.querySelector('.error-detail')?.textContent).toContain('The model refused');
  });

  it.each([
    ['LimitExceeded', 'limit'],
    ['TimedOut', 'in time'],
  ] as const)('explains the final status %s', async (status, text) => {
    await answer(testRun({ status }));

    expect(element.querySelector('.notice')?.textContent).toContain(text);
  });

  it('lists the assessments with evidence', async () => {
    await answer(
      testRun({
        assessments: [testAssessment(), testAssessment({ applicationId: 'a-2', score: 40 })],
      }),
    );

    expect(element.querySelectorAll('app-assessment-card')).toHaveLength(2);
    expect(element.querySelector('table.evidence')).not.toBeNull();
  });

  it('explains the CV flags on each assessment, as the card is not embedded here', async () => {
    await answer(testRun({ assessments: [testAssessment({ flags: ['HiddenText'] })] }));

    expect(element.querySelector('app-assessment-card')?.classList).not.toContain('embedded');
    expect(element.querySelector('app-assessment-card app-cv-flags .flag')?.textContent).toContain(
      'Hidden text detected',
    );
  });

  it('shows the shortlist proposal as plain text', async () => {
    await answer(
      testRun({
        proposal: testProposal({ summary: '<script>alert(1)</script>Two fit.' }),
      }),
    );

    expect(element.querySelector('.summary')?.textContent).toBe(
      '<script>alert(1)</script>Two fit.',
    );
    expect(element.querySelector('.summary script')).toBeNull();
    expect(element.querySelector('.proposal-status')?.textContent).toContain(
      'Waiting for your review',
    );
    expect(element.querySelector('.ranking .rank')?.textContent).toBe('1');
  });

  it('reloads the run once after a decision on the proposal', async () => {
    await answer(
      testRun({
        assessments: [testAssessment({ applicationId: 'a-1' })],
        proposal: testProposal(),
      }),
    );

    element.querySelector<HTMLButtonElement>('.actions button.secondary')!.click();
    fixture.detectChanges();
    const textarea = element.querySelector<HTMLTextAreaElement>('app-shortlist-dialog textarea')!;
    textarea.value = 'Wrong profile.';
    textarea.dispatchEvent(new Event('input'));
    element.querySelector<HTMLButtonElement>('app-shortlist-dialog button[type="submit"]')!.click();
    controller
      .expectOne('/api/shortlist-proposals/sp-1/dismiss')
      .flush(null, { status: 204, statusText: 'No Content' });
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/screening-runs/run-1').flush(
      testRun({
        proposal: testProposal({ status: 'Dismissed', decisionReason: 'Wrong profile.' }),
      }),
    );
    fixture.detectChanges();

    expect(element.querySelector('.proposal-status')?.textContent).toContain('Dismissed');
    expect(element.querySelector('.actions')).toBeNull();
  });

  async function failPoll(attempts: number) {
    for (let attempt = 0; attempt < attempts; attempt++) {
      controller
        .expectOne('/api/screening-runs/run-1')
        .flush({}, { status: 500, statusText: 'Server Error' });
      await vi.advanceTimersByTimeAsync(3000);
    }
  }

  it('retries a failed poll and keeps polling when the retry succeeds', async () => {
    await answer(testRun({ status: 'Running' }));
    await vi.advanceTimersByTimeAsync(3000);

    await failPoll(1);
    controller.expectOne('/api/screening-runs/run-1').flush(testRun({ status: 'Completed' }));
    fixture.detectChanges();

    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(element.querySelector('.poll-error')).toBeNull();
  });

  it('shows an inline error with a retry when polling keeps failing, and offers to resume', async () => {
    await answer(testRun({ status: 'Running' }));
    await vi.advanceTimersByTimeAsync(3000);

    await vi.advanceTimersByTimeAsync(0);
    await failPoll(3);
    controller
      .expectOne('/api/screening-runs/run-1')
      .flush({}, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Running');
    expect(element.querySelector('.poll-error')?.textContent).toContain('Check your connection');
    expect(element.querySelector('.live')?.textContent).not.toContain('Updating');
    await vi.advanceTimersByTimeAsync(10000);
    controller.expectNone('/api/screening-runs/run-1');

    element.querySelector<HTMLButtonElement>('.poll-error button')!.click();
    fixture.detectChanges();
    await answer(testRun({ status: 'Completed' }));
    expect(element.querySelector('.poll-error')).toBeNull();
    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Completed');
  });

  it('shows an error with a retry when the run cannot be loaded and stops polling', async () => {
    await vi.advanceTimersByTimeAsync(0);
    await failPoll(3);
    controller
      .expectOne('/api/screening-runs/run-1')
      .flush({}, { status: 500, statusText: 'Server Error' });
    fixture.detectChanges();

    expect(element.textContent).toContain('could not be loaded');
    await vi.advanceTimersByTimeAsync(10000);
    controller.expectNone('/api/screening-runs/run-1');

    element.querySelector<HTMLButtonElement>('button')!.click();
    fixture.detectChanges();
    await answer();
    expect(element.querySelector('h1')?.textContent).toBe('Screening run');
  });
});
