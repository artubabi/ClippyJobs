import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { LanguageService } from '../../../../core/i18n/language.service';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testSettings } from '../../fairness/fairness.testing';
import { testSummary } from '../job-postings.testing';
import { JobPostingsListComponent } from './job-postings-list.component';

describe('JobPostingsListComponent', () => {
  let fixture: ComponentFixture<JobPostingsListComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [JobPostingsListComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(JobPostingsListComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  async function respond(body: object[]) {
    controller.expectOne((request) => request.url === '/api/job-postings').flush(body);
    await fixture.whenStable();
  }

  function filterButton(label: string) {
    return Array.from(element.querySelectorAll<HTMLButtonElement>('.filter button')).find(
      (button) => button.textContent?.trim() === label,
    )!;
  }

  it('shows a loading message until the postings arrive', () => {
    expect(element.querySelector('.loading')?.textContent).toBe('Loading postings…');

    controller.expectOne('/api/job-postings').flush([]);
  });

  it('lists postings in a table with links, translated status, requirement count and date', async () => {
    await respond([
      testSummary({ id: 'p-1', title: 'Backend engineer', requirementCount: 3 }),
      testSummary({ id: 'p-2', title: 'Designer', status: 'Published', requirementCount: 1 }),
    ]);

    const rows = element.querySelectorAll('tbody tr');
    expect(rows).toHaveLength(2);
    expect(rows[0].querySelector('a')?.textContent).toBe('Backend engineer');
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe('/recruiter/job-postings/p-1');
    expect(rows[0].querySelectorAll('td')[0].textContent?.trim()).toBe('Draft');
    expect(rows[0].querySelectorAll('td')[1].textContent?.trim()).toBe('3');
    expect(rows[0].querySelectorAll('td')[2].textContent?.trim()).toBe('Nov 20, 2026');
    expect(rows[1].querySelectorAll('td')[0].textContent?.trim()).toBe('Published');
    expect(element.querySelector('th[scope="col"]')?.textContent?.trim()).toBe('Title');
  });

  it('links to the editor for a new posting', async () => {
    await respond([]);

    expect(element.querySelector('.heading a')?.getAttribute('href')).toBe(
      '/recruiter/job-postings/new',
    );
    expect(element.querySelector('.heading a')?.textContent?.trim()).toBe('New posting');
  });

  it('marks the active filter and reloads with the chosen status', async () => {
    await respond([]);
    expect(filterButton('All').getAttribute('aria-pressed')).toBe('true');

    filterButton('Published').click();
    await fixture.whenStable();

    const request = controller.expectOne((candidate) => candidate.url === '/api/job-postings');
    expect(request.request.params.get('status')).toBe('Published');
    request.flush([testSummary({ status: 'Published' })]);
    await fixture.whenStable();
    expect(filterButton('Published').getAttribute('aria-pressed')).toBe('true');
    expect(filterButton('All').getAttribute('aria-pressed')).toBe('false');
    expect(element.querySelectorAll('tbody tr')).toHaveLength(1);
  });

  it('invites to create the first posting when there are none', async () => {
    await respond([]);

    expect(element.querySelector('.empty-title')?.textContent).toBe('No postings yet');
    expect(element.querySelector('.empty a')?.textContent?.trim()).toBe('Create the first posting');
    expect(element.querySelector('table')).toBeNull();
  });

  it('says so when no posting has the chosen status', async () => {
    await respond([]);

    filterButton('Closed').click();
    await fixture.whenStable();
    controller.expectOne((request) => request.url === '/api/job-postings').flush([]);
    await fixture.whenStable();

    expect(element.querySelector('.empty')?.textContent?.trim()).toBe(
      'No postings with this status.',
    );
  });

  it('offers to try again after a failed load', async () => {
    controller
      .expectOne('/api/job-postings')
      .flush({ code: 'unexpected_error' }, { status: 500, statusText: 'Error' });
    await fixture.whenStable();
    expect(element.querySelector('.empty p')?.textContent).toBe(
      'The postings could not be loaded.',
    );

    element.querySelector<HTMLButtonElement>('.empty button')!.click();
    await fixture.whenStable();
    await respond([testSummary()]);

    expect(element.querySelectorAll('tbody tr')).toHaveLength(1);
  });

  it('offers a fairness audit for every posting, whatever its status', async () => {
    await respond([
      testSummary({ id: 'p-1', status: 'Draft' }),
      testSummary({ id: 'p-2', title: 'Designer', status: 'Published' }),
      testSummary({ id: 'p-3', title: 'Tester', status: 'Closed' }),
    ]);

    const actions = element.querySelectorAll<HTMLButtonElement>('tbody .audit-action');
    expect(actions).toHaveLength(3);
    expect(actions[0].textContent?.trim()).toBe('Fairness audit');
    expect(actions[1].getAttribute('aria-label')).toBe('Fairness audit for Designer');
  });

  it('opens the start dialog for the posting and closes it on cancel', async () => {
    await respond([testSummary({ id: 'p-2', title: 'Designer' })]);

    element.querySelector<HTMLButtonElement>('.audit-action')!.click();
    await fixture.whenStable();
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    await fixture.whenStable();

    expect(element.querySelector('app-fairness-start-dialog h2')?.textContent).toContain(
      'Designer',
    );
    element.querySelector<HTMLButtonElement>('app-fairness-start-dialog .secondary')!.click();
    await fixture.whenStable();
    expect(element.querySelector('app-fairness-start-dialog')).toBeNull();
    controller.match('/api/fairness-audits/estimate').forEach((request) => request.flush({}));
  });

  it('opens the report page of an audit once it has started', async () => {
    await respond([testSummary({ id: 'p-2', title: 'Designer' })]);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    element.querySelector<HTMLButtonElement>('.audit-action')!.click();
    await fixture.whenStable();
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    await fixture.whenStable();

    const dialog = fixture.debugElement.query((node) => node.name === 'app-fairness-start-dialog')
      .componentInstance as { started: { emit(id: string): void } };
    dialog.started.emit('audit-7');
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/recruiter/fairness-audits/audit-7');
    expect(element.querySelector('app-fairness-start-dialog')).toBeNull();
    controller.match('/api/fairness-audits/estimate').forEach((request) => request.flush({}));
  });

  it('shows the statuses and dates in the active language', async () => {
    await respond([testSummary({ status: 'Published' })]);

    TestBed.inject(LanguageService).use('pl');
    await fixture.whenStable();

    expect(element.querySelector('tbody .status')?.textContent?.trim()).toBe('Opublikowane');
    expect(element.querySelector('tbody .created')?.textContent?.trim()).toBe('20 lis 2026');
    expect(filterButton('Wszystkie')).toBeTruthy();
  });
});
