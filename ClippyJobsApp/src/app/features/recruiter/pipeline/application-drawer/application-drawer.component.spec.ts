import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testAssessment } from '../../screening/screening.testing';
import { testDetail } from '../pipeline.testing';
import { ApplicationDrawerComponent } from './application-drawer.component';

describe('ApplicationDrawerComponent', () => {
  let fixture: ComponentFixture<ApplicationDrawerComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let createObjectUrl: ReturnType<typeof vi.fn>;
  let revokeObjectUrl: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    createObjectUrl = vi.fn(() => 'blob:cv');
    revokeObjectUrl = vi.fn();
    vi.stubGlobal(
      'URL',
      Object.assign(URL, { createObjectURL: createObjectUrl, revokeObjectURL: revokeObjectUrl }),
    );
    await TestBed.configureTestingModule({
      imports: [ApplicationDrawerComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ApplicationDrawerComponent);
    fixture.componentRef.setInput('applicationId', 'a-1');
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => {
    controller.verify();
    vi.unstubAllGlobals();
  });

  async function load(detail = testDetail()) {
    controller.expectOne('/api/applications/a-1').flush(detail);
    controller.expectOne('/api/applications/a-1/cv').flush(new Blob(['%PDF']));
    await fixture.whenStable();
  }

  it('is a labelled modal dialog and focuses its close button', async () => {
    await load();

    const dialog = element.querySelector('[role="dialog"]')!;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(element.querySelector('h2')?.textContent?.trim()).toBe('K7M2Q9X4VB');
    expect(document.activeElement).toBe(element.querySelector('.close'));
  });

  it('shows the original PDF from a blob fetched through the API', async () => {
    await load();

    expect(createObjectUrl).toHaveBeenCalledOnce();
    const frame = element.querySelector('iframe')!;
    expect(frame.getAttribute('src')).toBe('blob:cv');
    expect(frame.getAttribute('title')).toBe('Original CV as a PDF');
    expect(element.querySelector('a[target="_blank"]')?.getAttribute('rel')).toBe('noopener');
  });

  it('releases the blob URL when it is closed', async () => {
    await load();

    fixture.destroy();

    expect(revokeObjectUrl).toHaveBeenCalledWith('blob:cv');
  });

  it('shows the sanitised text, the stage and the CV name', async () => {
    await load(testDetail({ stage: 'Shortlisted' }));

    expect(element.querySelector('.text')?.textContent).toContain('Senior backend engineer');
    expect(element.querySelector('.meta')?.textContent).toContain('backend-strong-01');
    expect(element.querySelector('.stage')?.textContent?.trim()).toBe('Shortlisted');
  });

  it('explains the flags', async () => {
    await load(testDetail({ flags: ['HiddenText', 'InstructionPattern'] }));

    const flags = Array.from(element.querySelectorAll('.flag')).map((flag) => flag.textContent);
    expect(flags[0]).toContain('Hidden text detected');
    expect(flags[0]).toContain('white or microscopic text');
    expect(flags[1]).toContain('Instruction-like text removed');
  });

  it('lists the audit history with actor and reason, and explains stage changes', async () => {
    await load(
      testDetail({
        stage: 'Rejected',
        rejectionReason: 'Lacks the mandatory experience',
        history: [
          {
            actor: 'System',
            action: 'JobApplication created',
            reason: null,
            occurredAt: '2026-11-20T12:00:00Z',
          },
          {
            actor: 'Recruiter',
            action:
              'JobApplication.Stage: New → Rejected; JobApplication.RejectionReason: null → Lacks the mandatory experience',
            reason: 'Lacks the mandatory experience',
            occurredAt: '2026-11-21T09:30:00Z',
          },
          {
            actor: 'Agent',
            action: 'JobApplication.Odd: 1 → 2',
            reason: null,
            occurredAt: '2026-11-22T09:30:00Z',
          },
        ],
      }),
    );

    const rows = Array.from(element.querySelectorAll('.history li'));
    expect(rows).toHaveLength(3);
    expect(rows[0].querySelector('.what')?.textContent?.trim()).toBe('Application submitted');
    expect(rows[0].querySelector('.who')?.textContent).toContain('System');
    expect(rows[1].querySelector('.what')?.textContent?.trim()).toBe('Moved from New to Rejected');
    expect(rows[1].querySelector('.who')?.textContent).toContain('Recruiter');
    expect(rows[1].querySelector('.reason')?.textContent).toContain(
      'Lacks the mandatory experience',
    );
    expect(rows[2].querySelector('.what')?.textContent?.trim()).toBe('JobApplication.Odd: 1 → 2');
    expect(element.querySelector('.rejection')?.textContent).toContain(
      'Lacks the mandatory experience',
    );
  });

  it('writes a step back from the shortlist in words with its reason', async () => {
    await load(
      testDetail({
        stage: 'Assessed',
        hasAssessment: true,
        history: [
          {
            actor: 'Recruiter',
            action: 'JobApplication.Stage: Shortlisted → Assessed',
            reason: 'Shortlisted by mistake',
            occurredAt: '2026-11-21T09:30:00Z',
          },
          {
            actor: 'Recruiter',
            action: 'JobApplication.Stage: Shortlisted → New',
            reason: null,
            occurredAt: '2026-11-22T09:30:00Z',
          },
        ],
      }),
    );

    const rows = Array.from(element.querySelectorAll('.history li'));
    expect(rows[0].querySelector('.what')?.textContent?.trim()).toBe(
      'Taken off the shortlist, back to Assessed',
    );
    expect(rows[0].querySelector('.who')?.textContent).toContain('Recruiter');
    expect(rows[0].querySelector('.reason')?.textContent).toContain('Shortlisted by mistake');
    expect(rows[1].querySelector('.what')?.textContent?.trim()).toBe(
      'Taken off the shortlist, back to New',
    );
    expect(rows[1].querySelector('.reason')).toBeNull();
  });

  it('marks an application the agent has assessed next to its stage', async () => {
    await load(testDetail({ stage: 'Shortlisted', hasAssessment: true }));

    expect(element.querySelector('.meta .assessed')?.textContent?.trim()).toBe('Assessed by agent');
  });

  it('offers the step back that matches the assessment', async () => {
    await load(testDetail({ stage: 'Shortlisted', hasAssessment: true }));
    const targets: string[] = [];
    fixture.componentInstance.unshortlist.subscribe((target) => targets.push(target));

    const back = Array.from(
      element.querySelectorAll<HTMLButtonElement>('app-application-actions button'),
    ).find((button) => button.textContent?.trim() === 'Back to assessed')!;
    back.click();

    expect(targets).toEqual(['Assessed']);
    expect(element.querySelector('.meta .assessed')).not.toBeNull();
  });

  it('shows the latest assessment with its evidence and links to its run', async () => {
    await load(
      testDetail({
        flags: ['HiddenText'],
        assessment: testAssessment({
          screeningRunId: 'run-7',
          flags: ['HiddenText'],
          requiresHumanReview: true,
        }),
      }),
    );

    const section = element.querySelector('section[aria-labelledby="drawer-assessment"]')!;
    expect(section.querySelector('h3')?.textContent?.trim()).toBe('Agent assessment');
    expect(section.querySelector('.score-value')?.textContent).toBe('86');
    expect(section.querySelector('.recommendation')?.textContent?.trim()).toBe(
      'Recommend shortlisting',
    );
    expect(section.querySelector('.rationale p')?.textContent).toContain('strong delivery record');
    expect(section.querySelector('.review')).not.toBeNull();
    // The drawer explains the flags once at the top; the embedded card does not repeat them.
    expect(section.querySelector('app-cv-flags')).toBeNull();
    expect(element.querySelectorAll('app-cv-flags')).toHaveLength(1);
    expect(section.querySelector('.evidence tbody td.quote')?.textContent).toBe(
      'Five years of C# and .NET in production',
    );
    expect(section.querySelector('.reference')).toBeNull();
    const link = section.querySelector<HTMLAnchorElement>('a.run-link')!;
    expect(link.getAttribute('href')).toBe('/recruiter/screening/runs/run-7');
    expect(link.textContent?.trim()).toBe('Open screening run');
    expect(section.querySelector('.not-assessed')).toBeNull();
  });

  it('says that an application is not assessed yet and offers no start button', async () => {
    await load();

    const section = element.querySelector('section[aria-labelledby="drawer-assessment"]')!;
    expect(section.querySelector('.not-assessed-title')?.textContent).toBe('Not assessed yet');
    expect(section.querySelector('.not-assessed')?.textContent).toContain('posting editor');
    expect(section.querySelector('.not-assessed')?.textContent).toContain('Screening page');
    expect(section.querySelector('button')).toBeNull();
    expect(section.querySelector('app-assessment-card')).toBeNull();
  });

  it('renders the agent text of the assessment as plain text, never as markup', async () => {
    const markup = '<img src=x onerror=alert(1)><b>bold</b>';
    await load(
      testDetail({
        assessment: testAssessment({
          rationale: markup,
          evidence: [
            {
              requirementId: 'r-1',
              requirementDescription: 'Five years of C#',
              requirementKind: 'Mandatory',
              level: 'Met',
              cvQuote: markup,
            },
          ],
        }),
      }),
    );

    const card = element.querySelector('app-assessment-card')!;
    expect(card.querySelector('img')).toBeNull();
    expect(card.querySelector('b')).toBeNull();
    expect(card.querySelector('.rationale p')?.textContent).toBe(markup);
    expect(card.querySelector('td.quote')?.textContent).toBe(markup);
  });

  it('shows the new assessment after a reload', async () => {
    await load();

    fixture.componentRef.setInput('version', 1);
    await fixture.whenStable();
    controller
      .expectOne('/api/applications/a-1')
      .flush(testDetail({ stage: 'Assessed', assessment: testAssessment({ score: 64 }) }));
    await fixture.whenStable();

    expect(element.querySelector('.not-assessed')).toBeNull();
    expect(element.querySelector('app-assessment-card .score-value')?.textContent).toBe('64');
  });

  it('offers the decisions for the current stage', async () => {
    await load(testDetail({ stage: 'Assessed' }));
    const shortlisted = vi.fn();
    const rejected = vi.fn();
    fixture.componentInstance.shortlist.subscribe(shortlisted);
    fixture.componentInstance.reject.subscribe(rejected);

    const buttons = element.querySelectorAll<HTMLButtonElement>('app-application-actions button');
    buttons[0].click();
    buttons[1].click();

    expect(shortlisted).toHaveBeenCalledOnce();
    expect(rejected).toHaveBeenCalledOnce();
  });

  it('reloads the detail when the version changes, but not the PDF', async () => {
    await load();

    fixture.componentRef.setInput('version', 1);
    await fixture.whenStable();

    controller.expectOne('/api/applications/a-1').flush(testDetail({ stage: 'Shortlisted' }));
    await fixture.whenStable();
    expect(element.querySelector('.stage')?.textContent?.trim()).toBe('Shortlisted');
  });

  it('says so when the detail or the PDF cannot be loaded', async () => {
    controller.expectOne('/api/applications/a-1').flush({}, { status: 500, statusText: 'Error' });
    controller
      .expectOne('/api/applications/a-1/cv')
      .flush(new Blob(), { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.querySelector('.problem')?.textContent).toBe(
      'The application could not be loaded.',
    );
  });

  it('shows a message when only the PDF fails', async () => {
    controller.expectOne('/api/applications/a-1').flush(testDetail());
    controller
      .expectOne('/api/applications/a-1/cv')
      .flush(new Blob(), { status: 404, statusText: 'Not found' });
    await fixture.whenStable();

    expect(element.querySelector('.problem')?.textContent).toBe(
      'The original CV could not be loaded.',
    );
    expect(element.querySelector('iframe')).toBeNull();
  });

  it('closes with the button, the backdrop and the Escape key', async () => {
    await load();
    const closed = vi.fn();
    fixture.componentInstance.closed.subscribe(closed);

    element.querySelector<HTMLButtonElement>('.close')!.click();
    element.querySelector<HTMLElement>('.scrim')!.click();
    element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(closed).toHaveBeenCalledTimes(3);
  });

  it('keeps the Tab key inside the drawer', async () => {
    await load();
    const last = Array.from(element.querySelectorAll<HTMLElement>('a[href], button, iframe')).at(
      -1,
    )!;
    last.focus();
    const event = new KeyboardEvent('keydown', { key: 'Tab', cancelable: true });

    element.dispatchEvent(event);

    expect(event.defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(element.querySelector('.close'));
  });

  it('gives the focus back to the element that opened it when it closes', async () => {
    const opener = document.createElement('button');
    document.body.append(opener);
    opener.focus();
    const other = TestBed.createComponent(ApplicationDrawerComponent);
    other.componentRef.setInput('applicationId', 'a-2');
    await other.whenStable();
    controller.expectOne('/api/applications/a-2').flush(testDetail({ id: 'a-2' }));
    controller.expectOne('/api/applications/a-2/cv').flush(new Blob(['%PDF']));
    await other.whenStable();
    await load();

    other.destroy();

    expect(document.activeElement).toBe(opener);
    opener.remove();
  });

  it('shows an error next to the old data when a reload fails, and drops it for another application', async () => {
    await load();

    fixture.componentRef.setInput('version', 1);
    await fixture.whenStable();
    controller.expectOne('/api/applications/a-1').flush({}, { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.querySelector('.problem[role="alert"]')?.textContent).toBe(
      'The application could not be loaded.',
    );
    expect(element.querySelector('.stage')).not.toBeNull();

    fixture.componentRef.setInput('applicationId', 'a-9');
    await fixture.whenStable();
    expect(element.querySelector('.stage')).toBeNull();
    controller.expectOne('/api/applications/a-9').flush({}, { status: 500, statusText: 'Error' });
    controller
      .expectOne('/api/applications/a-9/cv')
      .flush(new Blob(), { status: 500, statusText: 'Error' });
  });
});
