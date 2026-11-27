import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { testSummary } from '../careers.testing';
import { CareersListComponent } from './careers-list.component';

describe('CareersListComponent', () => {
  let fixture: ComponentFixture<CareersListComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CareersListComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(CareersListComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  async function respond(body: object[]) {
    controller.expectOne('/api/public/job-postings').flush(body);
    await fixture.whenStable();
  }

  it('has the page heading and an introduction from the start', () => {
    expect(element.querySelector('h1')?.textContent).toBe('Open positions');
    expect(element.querySelector('.intro')?.textContent).toContain('demo CVs');

    controller.expectOne('/api/public/job-postings').flush([]);
  });

  it('shows a loading message until the postings arrive', () => {
    expect(element.querySelector('.loading')?.textContent).toBe('Loading positions…');

    controller.expectOne('/api/public/job-postings').flush([]);
  });

  it('lists every posting with a link to its page and its description', async () => {
    await respond([
      testSummary({ id: 'p-1', title: 'Backend .NET Developer', description: 'First text' }),
      testSummary({ id: 'p-2', title: 'Data Analyst', description: 'Second text' }),
    ]);

    const links = Array.from(element.querySelectorAll<HTMLAnchorElement>('h2 a'));
    expect(links.map((link) => link.textContent?.trim())).toEqual([
      'Backend .NET Developer',
      'Data Analyst',
    ]);
    expect(links.map((link) => link.getAttribute('href'))).toEqual([
      '/careers/p-1',
      '/careers/p-2',
    ]);
    expect(Array.from(element.querySelectorAll('.summary')).map((p) => p.textContent)).toEqual([
      'First text',
      'Second text',
    ]);
  });

  it('shows an invitation to come back when no position is open', async () => {
    await respond([]);

    expect(element.querySelector('.empty-title')?.textContent).toBe('No open positions right now');
    expect(element.querySelector('ul')).toBeNull();
  });

  it('shows an error with a retry button when loading fails and loads again on retry', async () => {
    controller
      .expectOne('/api/public/job-postings')
      .flush({}, { status: 500, statusText: 'Error' });
    await fixture.whenStable();

    expect(element.textContent).toContain('The open positions could not be loaded.');

    element.querySelector<HTMLButtonElement>('button')?.click();
    await respond([testSummary()]);

    expect(element.querySelectorAll('h2 a')).toHaveLength(1);
  });

  it('translates its texts when the language changes', async () => {
    await respond([]);
    const { LanguageService } = await import('../../../core/i18n/language.service');

    TestBed.inject(LanguageService).use('pl');
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toBe('Otwarte stanowiska');
  });
});
