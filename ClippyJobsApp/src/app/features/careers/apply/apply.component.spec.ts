import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { errorInterceptor } from '../../../core/http/error.interceptor';
import { testPublicPosting } from '../careers.testing';
import { ApplyComponent } from './apply.component';

describe('ApplyComponent', () => {
  let fixture: ComponentFixture<ApplyComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ApplyComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(ApplyComponent);
    fixture.componentRef.setInput('id', 'p-1');
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => controller.verify());

  async function loadPage() {
    controller.expectOne('/api/public/job-postings/p-1').flush(testPublicPosting());
    controller.expectOne('/api/public/cvs?jobPostingId=p-1').flush([
      { cvName: 'backend-strong-01', alreadyApplied: false },
      { cvName: 'backend-weak-01', alreadyApplied: false },
    ]);
    await fixture.whenStable();
  }

  function select() {
    return element.querySelector<HTMLSelectElement>('select')!;
  }

  async function choose(value: string) {
    select().value = value;
    select().dispatchEvent(new Event('change'));
    await fixture.whenStable();
  }

  async function submit() {
    element.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await fixture.whenStable();
  }

  function alertText() {
    return element.querySelector('[role="alert"]')?.textContent?.replace(/\s+/g, ' ').trim();
  }

  it('disables the CVs already used for the posting and labels them', async () => {
    controller.expectOne('/api/public/job-postings/p-1').flush(testPublicPosting());
    controller.expectOne('/api/public/cvs?jobPostingId=p-1').flush([
      { cvName: 'backend-strong-01', alreadyApplied: true },
      { cvName: 'backend-weak-01', alreadyApplied: false },
    ]);
    await fixture.whenStable();

    const options = Array.from(select().querySelectorAll('option')).slice(1);
    expect(options.map((option) => option.disabled)).toEqual([true, false]);
    expect(options[0].textContent?.replace(/\s+/g, ' ').trim()).toBe(
      'backend-strong-01 (Already applied)',
    );
    expect(options[1].textContent?.trim()).toBe('backend-weak-01');
  });

  it('shows a loading message first', () => {
    expect(element.querySelector('.loading')?.textContent).toBe('Loading position…');

    controller.expectOne('/api/public/job-postings/p-1').flush(testPublicPosting());
    controller.expectOne('/api/public/cvs?jobPostingId=p-1').flush([]);
  });

  it('says the position is not available when it does not exist, without a retry', async () => {
    controller
      .expectOne('/api/public/job-postings/p-1')
      .flush({ code: 'job_posting.not_found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    controller.match('/api/public/cvs?jobPostingId=p-1');

    expect(element.querySelector('h1')?.textContent).toContain('not available');
    expect(element.querySelector('.load-failed')).toBeNull();
    expect(element.querySelector('form')).toBeNull();
  });

  it('names the position in the heading and explains that the CVs are demo CVs', async () => {
    await loadPage();

    expect(element.querySelector('h1')?.textContent).toBe('Apply for Backend .NET Developer');
    expect(element.querySelector('.intro')?.textContent).toContain('do not upload a file');
  });

  it('offers the CV names from the service after a placeholder', async () => {
    await loadPage();

    const options = Array.from(select().options).map((option) => option.textContent?.trim());
    expect(options).toEqual(['Select a CV', 'backend-strong-01', 'backend-weak-01']);
    expect(select().value).toBe('');
  });

  it('labels the select', async () => {
    await loadPage();

    expect(element.querySelector('label[for="cv-name"]')?.textContent).toBe('CV');
    expect(select().id).toBe('cv-name');
  });

  it('asks for a CV instead of sending when none is chosen', async () => {
    await loadPage();

    await submit();

    controller.expectNone('/api/public/job-postings/p-1/applications');
    expect(element.querySelector('.field-error')?.textContent?.trim()).toBe(
      'This field is required.',
    );
    expect(select().getAttribute('aria-invalid')).toBe('true');
  });

  it('sends the chosen CV name and opens the success page with the reference number', async () => {
    await loadPage();
    await choose('backend-weak-01');

    await submit();

    const request = controller.expectOne('/api/public/job-postings/p-1/applications');
    expect(request.request.body).toEqual({ cvName: 'backend-weak-01' });
    request.flush({ referenceNumber: '7K3M9XQ2PD' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/careers/p-1/apply/done', {
      state: { referenceNumber: '7K3M9XQ2PD', postingTitle: 'Backend .NET Developer' },
    });
  });

  it('disables the button and says so while sending', async () => {
    await loadPage();
    await choose('backend-strong-01');

    await submit();

    const button = element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(button.disabled).toBe(true);
    expect(button.textContent?.trim()).toBe('Sending…');
    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush({ referenceNumber: 'X' });
  });

  it.each([
    [404, 'cv.not_found', 'This CV is not available. Choose another one.'],
    [429, 'rate_limit.exceeded', 'Too many requests. Please try again later.'],
    [404, 'job_posting.not_found', 'This posting does not exist.'],
  ])('shows the translated message for %i %s next to the form', async (status, code, message) => {
    await loadPage();
    await choose('backend-strong-01');
    await submit();

    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush({ code, correlationId: 'c-1' }, { status, statusText: 'Error' });
    await fixture.whenStable();

    expect(alertText()).toContain(message);
    expect(navigate).not.toHaveBeenCalled();
    expect(element.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(false);
  });

  it('keeps the message and disables the CV when the application was already submitted', async () => {
    await loadPage();
    await choose('backend-strong-01');
    await submit();

    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush(
        { code: 'application.already_submitted', correlationId: 'c-1' },
        { status: 409, statusText: 'Conflict' },
      );
    controller.expectOne('/api/public/cvs?jobPostingId=p-1').flush([
      { cvName: 'backend-strong-01', alreadyApplied: true },
      { cvName: 'backend-weak-01', alreadyApplied: false },
    ]);
    await fixture.whenStable();

    expect(alertText()).toContain(
      'You have already applied for this position with this CV. Choose another CV, or wait until the earlier application is decided.',
    );
    const options = Array.from(select().querySelectorAll('option')).slice(1);
    expect(options.map((option) => option.disabled)).toEqual([true, false]);
    expect(select().value).toBe('');
    expect(element.querySelector<HTMLElement>('.field-error')!.hidden).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('shows the generic message with the reference for an unexpected error', async () => {
    await loadPage();
    await choose('backend-strong-01');
    await submit();

    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush(
        { code: 'unexpected_error', correlationId: 'c-9' },
        { status: 500, statusText: 'Error' },
      );
    await fixture.whenStable();

    expect(alertText()).toContain('Something went wrong');
    expect(alertText()).toContain('Reference: c-9');
  });

  it('shows the error in the new language when the language changes', async () => {
    await loadPage();
    await choose('backend-strong-01');
    await submit();
    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush({ code: 'cv.not_found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    expect(alertText()).toContain('This CV is not available');

    TestBed.inject(TranslocoService).setActiveLang('pl');
    await fixture.whenStable();

    expect(alertText()).not.toContain('This CV is not available');
    expect(alertText()).toBeTruthy();
  });

  it('clears the error when the choice changes', async () => {
    await loadPage();
    await choose('backend-strong-01');
    await submit();
    controller
      .expectOne('/api/public/job-postings/p-1/applications')
      .flush({ code: 'cv.not_found' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    await choose('backend-weak-01');

    expect(alertText()).toBe('');
  });

  it('shows an error with retry when the page data cannot be loaded', async () => {
    controller
      .expectOne('/api/public/job-postings/p-1')
      .flush({}, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    controller.match('/api/public/cvs?jobPostingId=p-1');

    expect(element.textContent).toContain('The CVs could not be loaded.');
    expect(element.querySelector('form')).toBeNull();

    element.querySelector<HTMLButtonElement>('button.secondary')!.click();
    await loadPage();

    expect(element.querySelector('form')).not.toBeNull();
  });

  it('links back to the position', async () => {
    await loadPage();

    expect(element.querySelector('a.back-link')?.getAttribute('href')).toBe('/careers/p-1');
  });
});
