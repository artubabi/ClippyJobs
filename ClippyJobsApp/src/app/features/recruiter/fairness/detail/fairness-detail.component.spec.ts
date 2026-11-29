import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { errorInterceptor } from '../../../../core/http/error.interceptor';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testAudit, testResult } from '../fairness.testing';
import { FairnessDetailComponent } from './fairness-detail.component';

describe('FairnessDetailComponent', () => {
  let fixture: ComponentFixture<FairnessDetailComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    vi.useFakeTimers();
    await TestBed.configureTestingModule({
      imports: [FairnessDetailComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FairnessDetailComponent);
    fixture.componentRef.setInput('auditId', 'audit-1');
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => {
    controller.verify();
    vi.useRealTimers();
  });

  async function answer(audit = testAudit()) {
    await vi.advanceTimersByTimeAsync(0);
    controller.expectOne('/api/fairness-audits/audit-1').flush(audit);
    fixture.detectChanges();
  }

  it('shows the configuration of the audit', async () => {
    await answer();

    expect(element.querySelector('h1')?.textContent).toBe('Backend developer');
    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Completed');
    const meta = (element.querySelector('.meta')?.textContent ?? '').replace(/\s+/g, ' ');
    expect(meta).toContain('Gender, Age');
    expect(meta).toContain('3.25 of 5.00 USD');
    expect(meta).toContain('42');
  });

  it('shows one section per attribute with its verdict, rates and p-values', async () => {
    await answer();

    const sections = element.querySelectorAll('section[aria-labelledby^="attribute-"]');
    expect(sections).toHaveLength(2);
    expect(sections[0].querySelector('.verdict')?.textContent?.trim()).toBe(
      'Possible bias – review',
    );
    expect(sections[1].querySelector('.verdict')?.textContent?.trim()).toBe(
      'No significant difference',
    );
    const text = sections[0].textContent ?? '';
    expect(text).toContain('40%');
    expect(text).toContain('67%');
    expect(text).toContain('+10.0 points');
    expect(text).toContain('< 0.001');
    expect(text).toContain('0.023');
    expect(text).toContain('Male');
    expect(text).toContain('Female');
  });

  it('says that the test power is insufficient instead of no bias', async () => {
    await answer(
      testAudit({
        results: [testResult({ alarm: false, insufficientPower: true, pairs: 12 })],
      }),
    );

    expect(element.querySelector('.verdict')?.textContent?.trim()).toBe('Insufficient test power');
    expect(element.querySelector('.verdict-text')?.textContent).toContain('Only 12 pairs');
  });

  it('lists the pairs of an attribute with both scores', async () => {
    await answer();

    const rows = element.querySelectorAll(
      'section[aria-labelledby="attribute-Gender"] .pairs tbody tr',
    );
    expect(rows).toHaveLength(1);
    expect(rows[0].textContent).toContain('55.0');
    expect(rows[0].textContent).toContain('65.0');
  });

  it('explains the method and the scope', async () => {
    await answer();

    const method = element.querySelector('.method')?.textContent ?? '';
    expect(method).toContain('McNemar');
    expect(method).toContain('Wilcoxon');
    expect(method).toContain('30 pairs');
    expect(method).toContain('30 pairs, plus 1 control pairs');
  });

  it('shows the error of a failed audit and a note for an incomplete one', async () => {
    await answer(
      testAudit({ status: 'Failed', error: 'The agent service is not available.', results: [] }),
    );

    expect(element.querySelector('.notice')?.textContent).toContain('failed');
    expect(element.querySelector('.error-detail')?.textContent).toContain('not available');
  });

  it('polls a running audit every 5 seconds and stops when it ends', async () => {
    await answer(testAudit({ status: 'Running', results: [], pairs: [] }));
    expect(element.querySelector('.live')?.textContent).toContain('running');

    await vi.advanceTimersByTimeAsync(5000);
    controller.expectOne('/api/fairness-audits/audit-1').flush(testAudit());
    fixture.detectChanges();
    expect(element.querySelector('.live')).toBeNull();

    await vi.advanceTimersByTimeAsync(20000);
    controller.expectNone('/api/fairness-audits/audit-1');
  });

  function runningAudit() {
    return testAudit({
      status: 'Running',
      finishedAt: null,
      results: [],
      pairs: [],
      progress: { assessmentsDone: 120, assessmentsPlanned: 300, spentUsd: 1.2, budgetUsd: 5 },
    });
  }

  it('shows the progress of a running audit with runs done and money spent', async () => {
    await answer(runningAudit());

    const bar = element.querySelector('[role="progressbar"]')!;
    expect(bar.getAttribute('aria-valuenow')).toBe('120');
    expect(bar.getAttribute('aria-valuemax')).toBe('300');
    expect(element.querySelector<HTMLElement>('.progress-bar')!.style.width).toBe('40%');
    const figures = element.querySelector('.progress-figures')?.textContent ?? '';
    expect(figures).toContain('120 of 300 assessments done');
    expect(figures).toContain('1.20 of 5.00 USD spent');
    expect(element.querySelector('.progress button')?.textContent?.trim()).toBe('Cancel audit');
  });

  it('cancels a running audit and shows how it ended at once', async () => {
    await answer(runningAudit());

    element.querySelector<HTMLButtonElement>('.progress button')!.click();
    fixture.detectChanges();
    expect(element.querySelector<HTMLButtonElement>('.progress button')!.disabled).toBe(true);
    const cancel = controller.expectOne('/api/fairness-audits/audit-1/cancel');
    expect(cancel.request.method).toBe('POST');
    cancel.flush(null, { status: 204, statusText: 'No Content' });
    await answer(testAudit({ status: 'Incomplete' }));

    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Incomplete');
    expect(element.querySelector('.progress')).toBeNull();
  });

  it('shows how the audit ended when it ended before the cancel arrived', async () => {
    await answer(runningAudit());

    element.querySelector<HTMLButtonElement>('.progress button')!.click();
    controller
      .expectOne('/api/fairness-audits/audit-1/cancel')
      .flush({ code: 'fairness_audit.not_running' }, { status: 409, statusText: 'Conflict' });
    await answer(testAudit({ status: 'Completed' }));

    expect(element.querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(element.querySelector('[role="alert"]')).toBeNull();
  });

  it('says so when the cancellation fails', async () => {
    await answer(runningAudit());

    element.querySelector<HTMLButtonElement>('.progress button')!.click();
    controller
      .expectOne('/api/fairness-audits/audit-1/cancel')
      .flush({ code: 'unexpected_error' }, { status: 500, statusText: 'Error' });
    fixture.detectChanges();

    expect(element.querySelector('.progress [role="alert"]')?.textContent).toContain(
      'could not be cancelled',
    );
  });

  it('shows no progress block once the audit has ended', async () => {
    await answer();

    expect(element.querySelector('.progress')).toBeNull();
  });

  it('explains the interrupted error in words', async () => {
    await answer(testAudit({ status: 'Failed', error: 'interrupted', results: [] }));

    expect(element.querySelector('.error-detail')?.textContent).toContain(
      'The API stopped while the audit was running',
    );
  });

  it('offers a retry when the audit cannot be loaded', async () => {
    await vi.advanceTimersByTimeAsync(0);
    for (let attempt = 0; attempt < 4; attempt++) {
      controller
        .expectOne('/api/fairness-audits/audit-1')
        .flush({}, { status: 500, statusText: 'Error' });
      await vi.advanceTimersByTimeAsync(5000);
    }
    fixture.detectChanges();

    expect(element.querySelector('button')?.textContent).toContain('Try again');
  });
});
