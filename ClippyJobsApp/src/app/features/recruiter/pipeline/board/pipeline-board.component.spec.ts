import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LanguageService } from '../../../../core/i18n/language.service';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testSummary } from '../../job-postings/job-postings.testing';
import { testDetail, testItem } from '../pipeline.testing';
import { PipelineBoardComponent } from './pipeline-board.component';

describe('PipelineBoardComponent', () => {
  let fixture: ComponentFixture<PipelineBoardComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  const items = [
    testItem({ id: 'a-1', referenceNumber: 'AAAAAAAAAA', stage: 'New' }),
    testItem({ id: 'a-2', referenceNumber: 'BBBBBBBBBB', stage: 'New', flags: ['HiddenText'] }),
    testItem({ id: 'a-3', referenceNumber: 'CCCCCCCCCC', stage: 'Shortlisted' }),
    testItem({ id: 'a-4', referenceNumber: 'DDDDDDDDDD', stage: 'Rejected' }),
  ];

  beforeEach(async () => {
    vi.stubGlobal(
      'URL',
      Object.assign(URL, { createObjectURL: () => 'blob:cv', revokeObjectURL: () => undefined }),
    );
    await TestBed.configureTestingModule({
      imports: [PipelineBoardComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(PipelineBoardComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => {
    controller.verify();
    vi.unstubAllGlobals();
  });

  async function loadBoard(
    postings = [testSummary({ id: 'p-1', title: 'Backend', status: 'Published' })],
  ) {
    controller.expectOne('/api/job-postings').flush(postings);
    await fixture.whenStable();
    controller.expectOne('/api/job-postings/p-1/applications').flush(items);
    await fixture.whenStable();
  }

  function lane(title: string) {
    return Array.from(element.querySelectorAll('.lane')).find(
      (section) => section.querySelector('.lane-title')?.firstChild?.textContent?.trim() === title,
    )!;
  }

  async function click(button: HTMLButtonElement) {
    button.click();
    await fixture.whenStable();
  }

  function button(scope: Element | HTMLElement, label: string) {
    return Array.from(scope.querySelectorAll('button')).find(
      (candidate) => candidate.textContent?.trim() === label,
    ) as HTMLButtonElement;
  }

  it('shows a column per stage with counts and the cards in their stage', async () => {
    await loadBoard();

    const titles = Array.from(element.querySelectorAll('.lane-title')).map((title) =>
      title.textContent?.replace(/\s+/g, ' ').trim(),
    );
    expect(titles).toEqual([
      'New 2',
      'Assessed 0',
      'Shortlisted 1',
      'Interviewed 0',
      'Offer 0',
      'Rejected 1',
    ]);
    expect(lane('New').querySelectorAll('app-application-card')).toHaveLength(2);
    expect(lane('Shortlisted').querySelector('.reference')?.textContent).toBe('CCCCCCCCCC');
    expect(lane('Assessed').querySelector('.lane-empty')?.textContent).toBe('Nothing here.');
  });

  it('marks flagged CVs with a warning badge on the card', async () => {
    await loadBoard();

    const flagged = lane('New').querySelectorAll('.card')[1];
    expect(flagged.classList).toContain('flagged');
    expect(flagged.querySelector('.flag')?.textContent).toContain('Hidden text detected');
    expect(lane('New').querySelectorAll('.flag')).toHaveLength(1);
  });

  it('does not offer draft postings and selects the first one', async () => {
    await loadBoard([
      testSummary({ id: 'd-1', title: 'A draft', status: 'Draft' }),
      testSummary({ id: 'p-1', title: 'Backend', status: 'Published' }),
      testSummary({ id: 'p-2', title: 'Old', status: 'Closed' }),
    ]);

    const options = Array.from(element.querySelectorAll('option')).map((option) =>
      option.textContent?.trim(),
    );
    expect(options).toEqual(['Backend (Published)', 'Old (Closed)']);
  });

  it('preselects the posting and opens the application named in the query string', async () => {
    fixture.componentRef.setInput('posting', 'p-2');
    fixture.componentRef.setInput('application', 'a-3');
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings')
      .flush([
        testSummary({ id: 'p-1', title: 'Backend', status: 'Published' }),
        testSummary({ id: 'p-2', title: 'Old', status: 'Closed' }),
      ]);
    await fixture.whenStable();

    controller.expectOne('/api/job-postings/p-2/applications').flush(items);
    controller
      .expectOne('/api/applications/a-3')
      .flush(testDetail({ id: 'a-3', stage: 'Shortlisted' }));
    controller.expectOne('/api/applications/a-3/cv').flush(new Blob(['%PDF']));
    await fixture.whenStable();
    expect(element.querySelector('select')?.value).toBe('p-2');
    expect(element.querySelector('app-application-drawer')).not.toBeNull();
  });

  it('shows the latest assessment score on the card', async () => {
    controller
      .expectOne('/api/job-postings')
      .flush([testSummary({ id: 'p-1', title: 'Backend', status: 'Published' })]);
    await fixture.whenStable();
    controller.expectOne('/api/job-postings/p-1/applications').flush([
      testItem({
        id: 'a-9',
        referenceNumber: 'ZZZZZZZZZZ',
        stage: 'Assessed',
        latestAssessment: {
          screeningRunId: 'run-1',
          score: 77,
          recommendation: 'Hold',
          requiresHumanReview: true,
        },
      }),
    ]);
    await fixture.whenStable();

    const card = lane('Assessed').querySelector('app-application-card')!;
    expect(card.querySelector('.score')?.textContent).toBe('77');
    expect(card.querySelector('.recommendation')?.textContent?.trim()).toBe('Hold');
    expect(card.querySelector('.review')?.textContent).toContain('human review');
  });

  it('loads the applications of the chosen posting', async () => {
    await loadBoard([
      testSummary({ id: 'p-1', title: 'Backend', status: 'Published' }),
      testSummary({ id: 'p-2', title: 'Old', status: 'Closed' }),
    ]);

    const select = element.querySelector('select')!;
    select.value = 'p-2';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    controller.expectOne('/api/job-postings/p-2/applications').flush([]);
    await fixture.whenStable();
    expect(element.querySelectorAll('app-application-card')).toHaveLength(0);
  });

  it('invites to publish a posting when there is nothing to follow', async () => {
    controller.expectOne('/api/job-postings').flush([testSummary({ status: 'Draft' })]);
    await fixture.whenStable();

    expect(element.querySelector('.empty-title')?.textContent).toBe(
      'No applications to follow yet',
    );
    expect(element.querySelector('.empty a')?.getAttribute('href')).toBe('/recruiter/job-postings');
  });

  it('offers to try again when the applications cannot be loaded', async () => {
    controller
      .expectOne('/api/job-postings')
      .flush([testSummary({ id: 'p-1', status: 'Published' })]);
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings/p-1/applications')
      .flush({}, { status: 500, statusText: 'Error' });
    await fixture.whenStable();
    expect(element.querySelector('.empty p')?.textContent).toBe(
      'The applications could not be loaded.',
    );

    await click(element.querySelector<HTMLButtonElement>('.empty button')!);
    controller.expectOne('/api/job-postings/p-1/applications').flush(items);
    await fixture.whenStable();

    expect(element.querySelectorAll('app-application-card')).toHaveLength(4);
  });

  it('drops a reload of the previous posting when another posting is chosen meanwhile', async () => {
    await loadBoard([
      testSummary({ id: 'p-1', title: 'Backend', status: 'Published' }),
      testSummary({ id: 'p-2', title: 'Other', status: 'Published' }),
    ]);
    await click(button(lane('New').querySelector('app-application-card')!, 'Shortlist'));
    controller.expectOne('/api/applications/a-1/shortlist').flush(null);
    await fixture.whenStable();
    const stale = controller.expectOne('/api/job-postings/p-1/applications');

    const select = element.querySelector('select')!;
    select.value = 'p-2';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    controller.expectOne('/api/job-postings/p-2/applications').flush([]);
    await fixture.whenStable();

    expect(stale.cancelled).toBe(true);
    expect(element.querySelectorAll('app-application-card')).toHaveLength(0);
  });

  it('shortlists from the card and reloads the board', async () => {
    await loadBoard();

    await click(button(lane('New').querySelector('app-application-card')!, 'Shortlist'));

    const request = controller.expectOne('/api/applications/a-1/shortlist');
    expect(request.request.method).toBe('POST');
    request.flush(null);
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings/p-1/applications')
      .flush([testItem({ id: 'a-1', stage: 'Shortlisted' })]);
    await fixture.whenStable();
    expect(lane('Shortlisted').querySelectorAll('app-application-card')).toHaveLength(1);
    expect(lane('New').querySelectorAll('app-application-card')).toHaveLength(0);
  });

  it('marks a shortlisted application as interviewed', async () => {
    await loadBoard();

    await click(button(lane('Shortlisted'), 'Mark as interviewed'));

    const request = controller.expectOne('/api/applications/a-3/move');
    expect(request.request.body).toEqual({ stage: 'Interviewed' });
    request.flush(null);
    await fixture.whenStable();
    controller.expectOne('/api/job-postings/p-1/applications').flush(items);
  });

  it('rejects with a required reason that is sent to the API', async () => {
    await loadBoard();

    await click(button(lane('New').querySelector('app-application-card')!, 'Reject'));
    const dialog = element.querySelector('app-reject-dialog')!;
    expect(dialog.querySelector('h2')?.textContent?.trim()).toBe('Reject application AAAAAAAAAA');
    await click(button(dialog as HTMLElement, 'Reject candidate'));
    expect(dialog.querySelector('.field-error')?.textContent).toBe('This field is required.');
    controller.expectNone('/api/applications/a-1/reject');

    const textarea = dialog.querySelector('textarea')!;
    textarea.value = 'Lacks the mandatory experience';
    textarea.dispatchEvent(new Event('input'));
    await click(button(dialog as HTMLElement, 'Reject candidate'));

    const request = controller.expectOne('/api/applications/a-1/reject');
    expect(request.request.body).toEqual({ reason: 'Lacks the mandatory experience' });
    request.flush(null);
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings/p-1/applications')
      .flush([testItem({ id: 'a-1', stage: 'Rejected' })]);
    await fixture.whenStable();
    expect(element.querySelector('app-reject-dialog')).toBeNull();
    expect(lane('Rejected').querySelectorAll('app-application-card')).toHaveLength(1);
  });

  it('keeps the dialog open when the rejection fails', async () => {
    await loadBoard();
    await click(button(lane('New').querySelector('app-application-card')!, 'Reject'));
    const dialog = element.querySelector('app-reject-dialog') as HTMLElement;
    const textarea = dialog.querySelector('textarea')!;
    textarea.value = 'A reason';
    textarea.dispatchEvent(new Event('input'));

    await click(button(dialog, 'Reject candidate'));
    controller
      .expectOne('/api/applications/a-1/reject')
      .flush({ code: 'pipeline.transition_not_allowed' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('app-reject-dialog')).not.toBeNull();
  });

  it('does not reject when the dialog is cancelled', async () => {
    await loadBoard();
    await click(button(lane('New').querySelector('app-application-card')!, 'Reject'));

    await click(button(element.querySelector('app-reject-dialog') as HTMLElement, 'Cancel'));

    expect(element.querySelector('app-reject-dialog')).toBeNull();
  });

  it('steps back from the shortlist without a reason', async () => {
    await loadBoard();

    await click(button(lane('Shortlisted'), 'Back to new'));
    const dialog = element.querySelector('app-unshortlist-dialog') as HTMLElement;
    expect(dialog.querySelector('h2')?.textContent?.trim()).toBe('Move CCCCCCCCCC back to new');
    await click(button(dialog, 'Move back to new'));

    const request = controller.expectOne('/api/applications/a-3/unshortlist');
    expect(request.request.body).toEqual({ reason: null });
    request.flush(null);
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings/p-1/applications')
      .flush([testItem({ id: 'a-3', referenceNumber: 'CCCCCCCCCC', stage: 'New' })]);
    await fixture.whenStable();
    expect(element.querySelector('app-unshortlist-dialog')).toBeNull();
    expect(lane('New').querySelectorAll('app-application-card')).toHaveLength(1);
  });

  it('steps an assessed application back to assessed with the reason', async () => {
    controller
      .expectOne('/api/job-postings')
      .flush([testSummary({ id: 'p-1', title: 'Backend', status: 'Published' })]);
    await fixture.whenStable();
    controller
      .expectOne('/api/job-postings/p-1/applications')
      .flush([testItem({ id: 'a-5', stage: 'Shortlisted', hasAssessment: true })]);
    await fixture.whenStable();

    await click(button(lane('Shortlisted'), 'Back to assessed'));
    const dialog = element.querySelector('app-unshortlist-dialog') as HTMLElement;
    const textarea = dialog.querySelector('textarea')!;
    textarea.value = '  Shortlisted by mistake ';
    textarea.dispatchEvent(new Event('input'));
    await click(button(dialog, 'Move back to assessed'));

    const request = controller.expectOne('/api/applications/a-5/unshortlist');
    expect(request.request.body).toEqual({ reason: 'Shortlisted by mistake' });
    request.flush(null);
    await fixture.whenStable();
    controller.expectOne('/api/job-postings/p-1/applications').flush([]);
  });

  it('does not step back when the dialog is cancelled', async () => {
    await loadBoard();
    await click(button(lane('Shortlisted'), 'Back to new'));

    await click(button(element.querySelector('app-unshortlist-dialog') as HTMLElement, 'Cancel'));

    expect(element.querySelector('app-unshortlist-dialog')).toBeNull();
    controller.expectNone('/api/applications/a-3/unshortlist');
  });

  it('opens the detail drawer with the original CV and closes it again', async () => {
    await loadBoard();

    await click(lane('Shortlisted').querySelector<HTMLButtonElement>('.cv')!);
    controller
      .expectOne('/api/applications/a-3')
      .flush(testDetail({ id: 'a-3', stage: 'Shortlisted' }));
    controller.expectOne('/api/applications/a-3/cv').flush(new Blob(['%PDF']));
    await fixture.whenStable();

    expect(element.querySelector('app-application-drawer iframe')).not.toBeNull();
    await click(element.querySelector<HTMLButtonElement>('app-application-drawer .close')!);
    expect(element.querySelector('app-application-drawer')).toBeNull();
  });

  it('refreshes the history in the open drawer after a decision made there', async () => {
    await loadBoard();
    await click(lane('Shortlisted').querySelector<HTMLButtonElement>('.cv')!);
    controller
      .expectOne('/api/applications/a-3')
      .flush(testDetail({ id: 'a-3', stage: 'Shortlisted' }));
    controller.expectOne('/api/applications/a-3/cv').flush(new Blob(['%PDF']));
    await fixture.whenStable();

    await click(
      button(element.querySelector('app-application-drawer') as HTMLElement, 'Mark as interviewed'),
    );
    controller.expectOne('/api/applications/a-3/move').flush(null);
    await fixture.whenStable();

    controller
      .expectOne('/api/applications/a-3')
      .flush(testDetail({ id: 'a-3', stage: 'Interviewed' }));
    controller.expectOne('/api/job-postings/p-1/applications').flush(items);
    await fixture.whenStable();
    expect(element.querySelector('app-application-drawer .stage')?.textContent?.trim()).toBe(
      'Interviewed',
    );
  });

  it('is translated', async () => {
    await loadBoard();
    TestBed.inject(LanguageService).use('pl');
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toBe('Proces rekrutacji');
    expect(lane('Nowe')).toBeTruthy();
  });
});
