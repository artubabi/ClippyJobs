import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { testPublicPosting } from '../careers.testing';
import { PostingDetailComponent } from './posting-detail.component';

describe('PostingDetailComponent', () => {
  let fixture: ComponentFixture<PostingDetailComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [PostingDetailComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(PostingDetailComponent);
    fixture.componentRef.setInput('id', 'p-1');
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  async function respond(body: object) {
    controller.expectOne('/api/public/job-postings/p-1').flush(body);
    await fixture.whenStable();
  }

  function items(heading: string) {
    const section = Array.from(element.querySelectorAll('section')).find(
      (candidate) => candidate.querySelector('h2')?.textContent?.trim() === heading,
    );
    return Array.from(section?.querySelectorAll('li') ?? []).map((item) =>
      item.textContent?.trim(),
    );
  }

  it('shows a loading message first', () => {
    expect(element.querySelector('.loading')?.textContent).toBe('Loading position…');

    controller.expectOne('/api/public/job-postings/p-1').flush(testPublicPosting());
  });

  it('shows the title and the description', async () => {
    await respond(testPublicPosting());

    expect(element.querySelector('h1')?.textContent).toBe('Backend .NET Developer');
    expect(element.querySelector('.description')?.textContent).toContain(
      'Design, build and operate',
    );
  });

  it('splits the requirements into must have and nice to have, keeping their order', async () => {
    await respond(testPublicPosting());

    expect(items('Must have')).toEqual([
      'Commercial experience with C#',
      'Designing and testing REST APIs',
    ]);
    expect(items('Nice to have')).toEqual(['Docker and containers']);
  });

  it('leaves out a requirements group that is empty', async () => {
    await respond(testPublicPosting({ requirements: [{ description: 'C#', kind: 'Mandatory' }] }));

    expect(element.querySelectorAll('section')).toHaveLength(1);
    expect(element.querySelector('section h2')?.textContent).toBe('Must have');
  });

  it('links to the apply page of the posting', async () => {
    await respond(testPublicPosting());

    const apply = element.querySelector<HTMLAnchorElement>('a.button');
    expect(apply?.textContent?.trim()).toBe('Apply for this position');
    expect(apply?.getAttribute('href')).toBe('/careers/p-1/apply');
  });

  it('links back to all open positions', async () => {
    await respond(testPublicPosting());

    expect(element.querySelector('a.back-link')?.getAttribute('href')).toBe('/careers');
  });

  it('shows that the position is not available when it cannot be loaded', async () => {
    controller
      .expectOne('/api/public/job-postings/p-1')
      .flush({ code: 'job_posting.not_found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toBe('This position is not available');
    expect(element.querySelector('a.button')?.getAttribute('href')).toBe('/careers');
    expect(element.querySelector('a[href$="/apply"]')).toBeNull();
  });

  it('loads another posting when the id changes', async () => {
    await respond(testPublicPosting());

    fixture.componentRef.setInput('id', 'p-2');
    await fixture.whenStable();
    controller
      .expectOne('/api/public/job-postings/p-2')
      .flush(testPublicPosting({ id: 'p-2', title: 'Data Analyst' }));
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toBe('Data Analyst');
  });
});
