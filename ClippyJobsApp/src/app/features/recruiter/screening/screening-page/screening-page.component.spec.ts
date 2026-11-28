import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testSummary } from '../../job-postings/job-postings.testing';
import { ScreeningPageComponent } from './screening-page.component';

describe('ScreeningPageComponent', () => {
  let fixture: ComponentFixture<ScreeningPageComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ScreeningPageComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ScreeningPageComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  async function loadPostings(
    postings = [
      testSummary({ id: 'p-0', title: 'Draft one', status: 'Draft' }),
      testSummary({ id: 'p-1', title: 'Backend', status: 'Published' }),
      testSummary({ id: 'p-2', title: 'Frontend', status: 'Published' }),
    ],
  ) {
    controller.expectOne('/api/job-postings').flush(postings);
    await fixture.whenStable();
  }

  it('offers the postings that are not drafts and shows the panel of the first', async () => {
    await loadPostings();

    const options = Array.from(element.querySelectorAll('option')).map((option) =>
      option.textContent?.replace(/\s+/g, ' ').trim(),
    );
    expect(options).toEqual(['Backend (Published)', 'Frontend (Published)']);
    controller.expectOne('/api/job-postings/p-1/screening-eligible-count');
    controller.expectOne('/api/job-postings/p-1/screening-runs');
    controller.expectOne('/api/agent-status');
  });

  it('preselects the posting from the query string', async () => {
    fixture.componentRef.setInput('posting', 'p-2');
    await loadPostings();

    controller.expectOne('/api/job-postings/p-2/screening-eligible-count');
    controller.expectOne('/api/job-postings/p-2/screening-runs');
    controller.expectOne('/api/agent-status');
  });

  it('explains when there is no posting to screen', async () => {
    await loadPostings([testSummary({ status: 'Draft' })]);

    expect(element.querySelector('.empty-title')?.textContent).toContain('No postings to screen');
  });
});
