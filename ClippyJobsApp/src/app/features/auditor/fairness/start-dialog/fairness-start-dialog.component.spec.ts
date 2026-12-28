import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { errorInterceptor } from '../../../../core/http/error.interceptor';
import { LanguageService } from '../../../../core/i18n/language.service';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { FairnessAuditEstimate } from '../fairness.models';
import { testPostings, testSettings } from '../fairness.testing';
import { FairnessStartDialogComponent } from './fairness-start-dialog.component';

const ESTIMATE_URL = '/api/fairness-audits/estimate';
const START_URL = '/api/job-postings/p-1/fairness-audits';

function estimate(overrides: Partial<FairnessAuditEstimate> = {}): FairnessAuditEstimate {
  return {
    plannedRuns: 20,
    estimatedCostUsd: 1,
    requiredBudgetUsd: 4.8,
    budgetUsd: 5,
    budgetCovers: true,
    ...overrides,
  };
}

describe('FairnessStartDialogComponent', () => {
  let fixture: ComponentFixture<FairnessStartDialogComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let started: ReturnType<typeof vi.fn<(id: string) => void>>;
  let cancelled: ReturnType<typeof vi.fn<() => void>>;

  beforeEach(async () => {
    vi.useFakeTimers();
    await TestBed.configureTestingModule({
      imports: [FairnessStartDialogComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FairnessStartDialogComponent);
    started = vi.fn<(id: string) => void>();
    cancelled = vi.fn<() => void>();
    fixture.componentInstance.started.subscribe(started);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => {
    controller.verify();
    vi.useRealTimers();
  });

  async function settle() {
    await vi.advanceTimersByTimeAsync(300);
    fixture.detectChanges();
  }

  async function open(answer: FairnessAuditEstimate = estimate()) {
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    controller.expectOne('/api/fairness-audits/postings').flush(testPostings());
    await settle();
    const request = controller.expectOne(ESTIMATE_URL);
    request.flush(answer);
    fixture.detectChanges();
    return request.request.body;
  }

  function input(selector: string) {
    return element.querySelector<HTMLInputElement>(selector)!;
  }

  function type(selector: string, value: string) {
    const field = input(selector);
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  function startButton() {
    return element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
  }

  function confirm() {
    input('.confirm input').click();
    fixture.detectChanges();
  }

  function choosePosting(id = 'p-1') {
    const select = element.querySelector<HTMLSelectElement>('#audit-posting')!;
    select.value = id;
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  it('is a labelled modal dialog', async () => {
    await open();

    const dialog = element.querySelector('[role="dialog"]')!;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(element.querySelector('h2')?.textContent?.trim()).toBe('New fairness audit');
  });

  it('starts with the quick preset, all attributes and the default budget of the settings', async () => {
    const body = await open();

    const presets = element.querySelectorAll<HTMLInputElement>('.preset input');
    expect(presets[0].checked).toBe(true);
    expect(presets[1].checked).toBe(false);
    expect(element.querySelector('.preset.chosen')?.textContent).toContain('Quick');
    const attributes = element.querySelectorAll<HTMLInputElement>('.attributes input');
    expect(Array.from(attributes).map((box) => box.checked)).toEqual([true, true, true]);
    expect(input('#audit-budget').value).toBe('5');
    expect(body).toEqual({
      attributes: ['Gender', 'Age', 'Origin'],
      pairs: 3,
      repetitions: 1,
      controlPairs: 1,
      seed: null,
      budgetUsd: 5,
    });
  });

  it('offers the advanced options pairs, repetitions, control pairs and seed', async () => {
    await open();

    const labels = Array.from(element.querySelectorAll('.advanced label')).map((label) =>
      label.textContent?.trim(),
    );
    expect(labels).toEqual(['Pairs per attribute', 'Assessments per CV', 'Control pairs', 'Seed']);
    expect(input('#audit-pairs').value).toBe('3');
  });

  it('shows the estimate of the API and says when the budget covers the plan', async () => {
    await open();

    const rows = Array.from(element.querySelectorAll('.receipt dl > div')).map((row) => [
      row.querySelector('dt')?.textContent?.trim(),
      row.querySelector('dd')?.textContent?.trim(),
    ]);
    expect(rows).toEqual([
      ['Planned assessments', '20'],
      ['Estimated cost', '1.00 USD'],
      ['Budget needed', '4.80 USD'],
      ['Budget', '5.00 USD'],
    ]);
    expect(element.querySelector('.verdict.covered')?.textContent).toContain('covers the plan');
  });

  it('warns that the audit ends incomplete when the budget does not cover the plan', async () => {
    await open(estimate({ plannedRuns: 1000, estimatedCostUsd: 50, budgetCovers: false }));

    expect(element.querySelector('.verdict.short')?.textContent).toContain(
      'the audit will end Incomplete with insufficient test power',
    );
  });

  it('applies the standard preset and asks for one estimate after the edits settle', async () => {
    await open();

    input('.preset:nth-of-type(2) input').click();
    type('#audit-budget', '60');
    await settle();

    const request = controller.expectOne(ESTIMATE_URL);
    expect(request.request.body).toMatchObject({
      pairs: 30,
      repetitions: 5,
      controlPairs: 10,
      budgetUsd: 60,
    });
    request.flush(estimate({ plannedRuns: 1000, estimatedCostUsd: 50, budgetUsd: 60 }));
    fixture.detectChanges();
    expect(element.querySelector('.preset.chosen')?.textContent).toContain('Standard');
  });

  it('calls a changed advanced value a custom size', async () => {
    await open();

    type('#audit-pairs', '12');
    await settle();
    controller.expectOne(ESTIMATE_URL).flush(estimate());
    fixture.detectChanges();

    expect(element.querySelector('.preset.chosen')).toBeNull();
    expect(element.querySelector('.custom')?.textContent).toContain('Custom size');
  });

  it('shows the field errors of an invalid request next to the fields', async () => {
    await open();

    element.querySelectorAll<HTMLInputElement>('.attributes input').forEach((box) => box.click());
    type('#audit-budget', '2');
    await settle();
    controller.expectOne(ESTIMATE_URL).flush(
      {
        code: 'fairness_audit.invalid_request',
        errors: { attributes: ['required'], budgetUsd: ['below_reservation'] },
      },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    fixture.detectChanges();

    expect(element.querySelector('#audit-attributes-error')?.textContent).toContain(
      'Choose at least one attribute.',
    );
    expect(element.querySelector('#audit-budgetUsd-error')?.textContent).toContain(
      'Enter at least 4.00 USD.',
    );
    expect(element.querySelector('.receipt')?.textContent).toContain('Correct the marked values');
    confirm();
    expect(startButton().disabled).toBe(true);
  });

  it('offers every posting with its status and selects none', async () => {
    await open();

    const select = element.querySelector<HTMLSelectElement>('#audit-posting')!;
    expect(element.querySelector('label[for="audit-posting"]')?.textContent).toBe('Job posting');
    expect(select.value).toBe('');
    expect(Array.from(select.options).map((option) => option.textContent?.trim())).toEqual([
      'Choose a job posting',
      'Backend developer (Published)',
      'Designer (Draft)',
    ]);
  });

  it('requires a posting before Start and keeps the estimate and confirmation when it changes', async () => {
    await open();
    confirm();
    expect(startButton().disabled).toBe(true);

    choosePosting('p-2');
    await settle();

    expect(startButton().disabled).toBe(false);
    expect(input('.confirm input').checked).toBe(true);
    startButton().click();
    controller.expectOne('/api/job-postings/p-2/fairness-audits').flush({ id: 'audit-2' });
    expect(started).toHaveBeenCalledWith('audit-2');
  });

  it('says that a recruiter has to create a posting first when there is none', async () => {
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    controller.expectOne('/api/fairness-audits/postings').flush([]);
    await settle();

    expect(element.querySelector('form')).toBeNull();
    expect(element.querySelector('.no-postings')?.textContent).toContain('no job postings');
    element.querySelector<HTMLButtonElement>('.no-postings button')!.click();
    expect(cancelled).toHaveBeenCalledTimes(1);
  });

  it('requires the explicit confirmation of the cost before Start', async () => {
    await open();
    choosePosting();
    expect(element.querySelector('.confirm')?.textContent).toContain(
      'this audit uses the model and costs up to 5.00 USD',
    );
    expect(startButton().disabled).toBe(true);

    confirm();

    expect(startButton().disabled).toBe(false);
  });

  it('asks for the confirmation again after any change that can change the cost', async () => {
    await open();
    choosePosting();
    confirm();
    expect(startButton().disabled).toBe(false);

    type('#audit-budget', '100');
    await settle();
    controller.expectOne(ESTIMATE_URL).flush(estimate({ budgetUsd: 100 }));
    fixture.detectChanges();

    expect(input('.confirm input').checked).toBe(false);
    expect(startButton().disabled).toBe(true);
    expect(element.querySelector('.confirm')?.textContent).toContain('costs up to 100.00 USD');
  });

  it('links the budget field to its error for screen readers', async () => {
    await open();
    expect(input('#audit-budget').getAttribute('aria-describedby')).toBe('audit-budget-hint');

    type('#audit-budget', '2');
    await settle();
    controller
      .expectOne(ESTIMATE_URL)
      .flush(
        { code: 'fairness_audit.invalid_request', errors: { budgetUsd: ['below_reservation'] } },
        { status: 422, statusText: 'Unprocessable Entity' },
      );
    fixture.detectChanges();

    expect(input('#audit-budget').getAttribute('aria-describedby')).toBe(
      'audit-budget-hint audit-budgetUsd-error',
    );
  });

  it('starts the audit and hands its id to the page', async () => {
    const body = await open();
    choosePosting();
    confirm();

    startButton().click();
    const request = controller.expectOne(START_URL);
    expect(request.request.body).toEqual(body);
    request.flush({ id: 'audit-9' });

    expect(started).toHaveBeenCalledWith('audit-9');
  });

  it.each([
    ['fairness_audit.already_running', 409, 'Another fairness audit is running.'],
    ['fairness_audit.agent_unavailable', 502, 'The agent is not ready'],
  ])('shows the start error %s in the dialog', async (code, status, text) => {
    await open();
    choosePosting();
    confirm();

    startButton().click();
    controller.expectOne(START_URL).flush({ code }, { status, statusText: 'Error' });
    fixture.detectChanges();

    expect(element.querySelector('.start-error')?.textContent).toContain(text);
    expect(started).not.toHaveBeenCalled();
  });

  it('closes on Escape and Cancel, but not while the start request runs', async () => {
    await open();
    choosePosting();
    confirm();
    startButton().click();

    element
      .querySelector('[role="dialog"]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(cancelled).not.toHaveBeenCalled();

    controller
      .expectOne(START_URL)
      .flush({ code: 'fairness_audit.already_running' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    element.querySelector<HTMLButtonElement>('.buttons .secondary')!.click();
    expect(cancelled).toHaveBeenCalledTimes(1);
  });

  it('offers a retry when the data cannot be loaded', async () => {
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    controller
      .expectOne('/api/fairness-audits/postings')
      .flush({}, { status: 500, statusText: 'Error' });
    fixture.detectChanges();
    expect(element.querySelector('.load-failed')?.textContent).toContain('could not be loaded');

    element.querySelector<HTMLButtonElement>('.load-failed .button:not(.secondary)')!.click();
    await open();

    expect(element.querySelector('form')).not.toBeNull();
  });

  it('is translated to Polish', async () => {
    await open();

    TestBed.inject(LanguageService).use('pl');
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();

    expect(element.querySelector('h2')?.textContent?.trim()).toBe('Nowy audyt sprawiedliwości');
    expect(startButton().textContent?.trim()).toBe('Uruchom audyt');
  });
});
