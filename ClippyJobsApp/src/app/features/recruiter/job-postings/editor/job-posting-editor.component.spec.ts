import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { errorInterceptor } from '../../../../core/http/error.interceptor';
import { NotificationService } from '../../../../core/notifications/notification.service';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { JobPosting } from '../job-posting.models';
import { testPosting, testRequirement } from '../job-postings.testing';
import { JobPostingEditorComponent } from './job-posting-editor.component';

describe('JobPostingEditorComponent', () => {
  let fixture: ComponentFixture<JobPostingEditorComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [JobPostingEditorComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });

  afterEach(() => {
    // The screening panel of a published posting loads its own data. Its tests are elsewhere.
    controller.match(
      (request) => request.url.includes('/screening-') || request.url === '/api/agent-status',
    );
    controller.verify();
  });

  async function openNew() {
    fixture = TestBed.createComponent(JobPostingEditorComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  async function open(posting: JobPosting) {
    fixture = TestBed.createComponent(JobPostingEditorComponent);
    element = fixture.nativeElement as HTMLElement;
    fixture.componentRef.setInput('id', posting.id);
    await fixture.whenStable();
    controller.expectOne(`/api/job-postings/${posting.id}`).flush(posting);
    await fixture.whenStable();
  }

  function type(selector: string, value: string) {
    const control = element.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    control.value = value;
    control.dispatchEvent(new Event('input'));
  }

  function buttons() {
    return Array.from(element.querySelectorAll<HTMLButtonElement>('button'));
  }

  function button(label: string) {
    return buttons().find((candidate) => candidate.textContent?.trim() === label);
  }

  async function submit(formSelector: string) {
    element.querySelector(formSelector)!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  function feedback() {
    return element.querySelector('[role="status"]')?.textContent?.trim();
  }

  const mandatory = testRequirement({ id: 'r-1', description: 'C#', kind: 'Mandatory' });
  const niceToHave = testRequirement({
    id: 'r-2',
    description: 'Docker',
    kind: 'NiceToHave',
    weight: 2,
  });

  describe('a new posting', () => {
    beforeEach(openNew);

    it('offers only creating the posting and explains where requirements go', () => {
      expect(element.querySelector('h1')?.textContent).toBe('New posting');
      expect(button('Create posting')).toBeTruthy();
      expect(button('Publish')).toBeUndefined();
      expect(button('Close posting')).toBeUndefined();
      expect(element.querySelector('.add-requirement')).toBeNull();
      expect(element.querySelector('.requirements .hint')?.textContent).toContain(
        'Create the posting first',
      );
    });

    it('does not load anything', () => {
      controller.expectNone(() => true);
    });

    it('shows required errors and sends nothing when the form is empty', async () => {
      await submit('form');

      expect(element.querySelector('#title-error')?.textContent?.trim()).toBe(
        'This field is required.',
      );
      expect(element.querySelector('#title')?.getAttribute('aria-describedby')).toBe('title-error');
      expect(element.querySelector('#title')?.getAttribute('aria-invalid')).toBe('true');
      expect(element.querySelector('#description-error')).not.toBeNull();
      controller.expectNone('/api/job-postings');
    });

    it('limits the length of the fields', () => {
      expect(element.querySelector('#title')?.getAttribute('maxlength')).toBe('200');
      expect(element.querySelector('#description')?.getAttribute('maxlength')).toBe('4000');
    });

    it('creates the posting and opens its editor with a confirmation', async () => {
      type('#title', 'Backend engineer');
      type('#description', 'Builds the platform');
      await submit('form');

      const request = controller.expectOne('/api/job-postings');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({
        title: 'Backend engineer',
        description: 'Builds the platform',
      });
      request.flush(testPosting({ id: 'new-id' }), { status: 201, statusText: 'Created' });
      await fixture.whenStable();

      expect(navigate).toHaveBeenCalledWith('/recruiter/job-postings/new-id', {
        replaceUrl: true,
        state: { feedbackKey: 'jobPostings.editor.feedback.created' },
      });
    });

    it('shows server field errors next to the fields in the active language', async () => {
      type('#title', 'x');
      type('#description', 'y');
      await submit('form');

      controller
        .expectOne('/api/job-postings')
        .flush(
          { code: 'validation_failed', errors: { title: ['too_long'], description: ['required'] } },
          { status: 400, statusText: 'Bad Request' },
        );
      await fixture.whenStable();

      expect(element.querySelector('#title-error')?.textContent?.trim()).toBe(
        'This text is too long.',
      );
      expect(element.querySelector('#description-error')?.textContent?.trim()).toBe(
        'This field is required.',
      );
    });

    it('clears a server field error when the user edits the form', async () => {
      type('#title', 'x');
      type('#description', 'y');
      await submit('form');
      controller
        .expectOne('/api/job-postings')
        .flush(
          { code: 'validation_failed', errors: { title: ['too_long'] } },
          { status: 400, statusText: 'Bad Request' },
        );
      await fixture.whenStable();

      type('#title', 'shorter');
      await fixture.whenStable();

      expect(element.querySelector('#title-error')).toBeNull();
    });
  });

  describe('a draft posting', () => {
    it('shows the saved values, status, dates, requirements and the draft actions', async () => {
      await open(testPosting({ requirements: [mandatory, niceToHave] }));

      expect(element.querySelector('h1')?.textContent).toBe('Backend engineer');
      expect(element.querySelector<HTMLInputElement>('#title')?.value).toBe('Backend engineer');
      expect(element.querySelector<HTMLTextAreaElement>('#description')?.value).toBe(
        'Builds the hiring platform',
      );
      expect(element.querySelector('.meta')?.textContent).toContain('Draft');
      expect(element.querySelector('.meta')?.textContent).toContain('Nov 20, 2026');
      const items = element.querySelectorAll('.requirement-list li');
      expect(items).toHaveLength(2);
      expect(items[0].textContent).toContain('C#');
      expect(items[0].textContent).toContain('Mandatory');
      expect(items[0].textContent).toContain('Importance 5 of 5');
      expect(items[1].textContent).toContain('Nice to have');
      expect(button('Save changes')).toBeTruthy();
      expect(button('Publish')).toBeTruthy();
      expect(button('Close posting')).toBeUndefined();
    });

    it('disables publishing and explains why while there is no mandatory requirement', async () => {
      await open(testPosting({ requirements: [niceToHave] }));

      expect(button('Publish')?.disabled).toBe(true);
      expect(element.querySelector('#action-hint')?.textContent?.trim()).toBe(
        'Add at least one mandatory requirement to publish this posting.',
      );
      expect(button('Publish')?.getAttribute('aria-describedby')).toBe('action-hint');
    });

    it('enables publishing with a mandatory requirement', async () => {
      await open(testPosting({ requirements: [mandatory] }));

      expect(button('Publish')?.disabled).toBe(false);
      expect(element.querySelector('#action-hint')).toBeNull();
    });

    it('asks to save edits before publishing', async () => {
      await open(testPosting({ requirements: [mandatory] }));

      type('#title', 'Senior backend engineer');
      await fixture.whenStable();

      expect(button('Publish')?.disabled).toBe(true);
      expect(element.querySelector('#action-hint')?.textContent).toContain('Save your changes');
    });

    it('saves changes and confirms', async () => {
      await open(testPosting());

      type('#title', 'Senior backend engineer');
      await submit('form');

      const request = controller.expectOne('/api/job-postings/p-1');
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({
        title: 'Senior backend engineer',
        description: 'Builds the hiring platform',
      });
      request.flush(testPosting({ title: 'Senior backend engineer' }));
      await fixture.whenStable();

      expect(feedback()).toBe('Changes saved.');
      expect(element.querySelector('h1')?.textContent).toBe('Senior backend engineer');
    });

    it('publishes and then offers closing instead', async () => {
      await open(testPosting({ requirements: [mandatory] }));

      button('Publish')!.click();
      await fixture.whenStable();
      const request = controller.expectOne('/api/job-postings/p-1/publish');
      expect(request.request.method).toBe('POST');
      request.flush(
        testPosting({
          status: 'Published',
          publishedAt: '2026-11-21T12:00:00Z',
          requirements: [mandatory],
        }),
      );
      await fixture.whenStable();

      expect(feedback()).toBe('Posting published.');
      expect(button('Publish')).toBeUndefined();
      expect(button('Close posting')).toBeTruthy();
      expect(element.querySelector('.meta')?.textContent).toContain('Nov 21, 2026');
    });

    it('shows the translated message when the server refuses to publish', async () => {
      await open(testPosting({ requirements: [mandatory] }));

      button('Publish')!.click();
      await fixture.whenStable();
      controller
        .expectOne('/api/job-postings/p-1/publish')
        .flush(
          { code: 'job_posting.no_mandatory_requirement', correlationId: 'c-1' },
          { status: 422, statusText: 'Unprocessable Entity' },
        );
      await fixture.whenStable();

      expect(TestBed.inject(NotificationService).notifications()[0].message).toBe(
        'A published posting needs at least one mandatory requirement.',
      );
      expect(button('Publish')?.disabled).toBe(false);
    });

    it('adds a requirement, clears the field and confirms', async () => {
      await open(testPosting());

      type('#requirement-description', 'Kubernetes');
      const kind = element.querySelector<HTMLSelectElement>('#requirement-kind')!;
      kind.value = 'NiceToHave';
      kind.dispatchEvent(new Event('change'));
      const weight = element.querySelector<HTMLSelectElement>('#requirement-weight')!;
      weight.selectedIndex = 1;
      weight.dispatchEvent(new Event('change'));
      await submit('.add-requirement');

      const request = controller.expectOne('/api/job-postings/p-1/requirements');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({
        description: 'Kubernetes',
        kind: 'NiceToHave',
        weight: 2,
      });
      request.flush(
        testPosting({
          requirements: [
            testRequirement({
              id: 'r-9',
              description: 'Kubernetes',
              kind: 'NiceToHave',
              weight: 2,
            }),
          ],
        }),
      );
      await fixture.whenStable();

      expect(feedback()).toBe('Requirement added.');
      expect(element.querySelector('.requirement-list')?.textContent).toContain('Kubernetes');
      expect(element.querySelector<HTMLInputElement>('#requirement-description')?.value).toBe('');
    });

    it('does not send an empty requirement', async () => {
      await open(testPosting());

      await submit('.add-requirement');

      expect(element.querySelector('#requirement-description-error')?.textContent?.trim()).toBe(
        'This field is required.',
      );
      controller.expectNone('/api/job-postings/p-1/requirements');
    });

    it('shows server errors of the requirement form next to its fields', async () => {
      await open(testPosting());
      type('#requirement-description', 'x');
      await submit('.add-requirement');

      controller
        .expectOne('/api/job-postings/p-1/requirements')
        .flush(
          { code: 'validation_failed', errors: { weight: ['out_of_range'] } },
          { status: 400, statusText: 'Bad Request' },
        );
      await fixture.whenStable();

      expect(element.querySelector('.add-requirement .field-error')?.textContent?.trim()).toBe(
        'This value is out of range.',
      );
    });

    it('removes a requirement', async () => {
      await open(testPosting({ requirements: [mandatory, niceToHave] }));

      element
        .querySelector<HTMLButtonElement>('button[aria-label="Remove requirement: Docker"]')!
        .click();
      await fixture.whenStable();
      const request = controller.expectOne('/api/job-postings/p-1/requirements/r-2');
      expect(request.request.method).toBe('DELETE');
      request.flush(testPosting({ requirements: [mandatory] }));
      await fixture.whenStable();

      expect(feedback()).toBe('Requirement removed.');
      expect(element.querySelectorAll('.requirement-list li')).toHaveLength(1);
    });
  });

  describe('a published posting', () => {
    const published = testPosting({
      status: 'Published',
      publishedAt: '2026-11-21T12:00:00Z',
      requirements: [mandatory, niceToHave],
    });

    it('offers saving and closing but not publishing', async () => {
      await open(published);

      expect(button('Save changes')).toBeTruthy();
      expect(button('Close posting')?.disabled).toBe(false);
      expect(button('Publish')).toBeUndefined();
    });

    it('keeps the only mandatory requirement and says why', async () => {
      await open(published);

      const remove = element.querySelector<HTMLButtonElement>(
        'button[aria-label="Remove requirement: C#"]',
      )!;
      expect(remove.disabled).toBe(true);
      expect(element.querySelector('.requirement-list + .hint')?.textContent).toContain(
        'at least one mandatory requirement',
      );
      expect(
        element.querySelector<HTMLButtonElement>('button[aria-label="Remove requirement: Docker"]')
          ?.disabled,
      ).toBe(false);
    });

    it('allows removing a mandatory requirement when another remains', async () => {
      await open(
        testPosting({
          status: 'Published',
          requirements: [mandatory, testRequirement({ id: 'r-3', description: 'SQL' })],
        }),
      );

      expect(
        element.querySelector<HTMLButtonElement>('button[aria-label="Remove requirement: C#"]')
          ?.disabled,
      ).toBe(false);
    });

    it('closes the posting and turns the page read-only', async () => {
      await open(published);

      button('Close posting')!.click();
      await fixture.whenStable();
      const request = controller.expectOne('/api/job-postings/p-1/close');
      expect(request.request.method).toBe('POST');
      request.flush({ ...published, status: 'Closed', closedAt: '2026-11-22T12:00:00Z' });
      await fixture.whenStable();

      expect(feedback()).toBe('Posting closed.');
      expect(element.querySelector('.note')?.textContent).toContain('can no longer be edited');
      expect(element.querySelector<HTMLInputElement>('#title')?.disabled).toBe(true);
    });
  });

  describe('a closed posting', () => {
    beforeEach(() =>
      open(
        testPosting({
          status: 'Closed',
          publishedAt: '2026-11-21T12:00:00Z',
          closedAt: '2026-11-22T12:00:00Z',
          requirements: [mandatory],
        }),
      ),
    );

    it('is read-only with a note and no actions', () => {
      expect(element.querySelector('.note')?.textContent).toContain('can no longer be edited');
      expect(element.querySelector<HTMLInputElement>('#title')?.disabled).toBe(true);
      expect(element.querySelector<HTMLTextAreaElement>('#description')?.disabled).toBe(true);
      expect(buttons()).toHaveLength(0);
      expect(element.querySelector('.add-requirement')).toBeNull();
      expect(element.querySelector('.requirement-list')?.textContent).toContain('C#');
      expect(element.querySelector('.meta')?.textContent).toContain('Nov 22, 2026');
    });
  });

  describe('a posting that cannot be loaded', () => {
    it('explains it and shows the translated error', async () => {
      fixture = TestBed.createComponent(JobPostingEditorComponent);
      element = fixture.nativeElement as HTMLElement;
      fixture.componentRef.setInput('id', 'missing');
      await fixture.whenStable();

      controller
        .expectOne('/api/job-postings/missing')
        .flush({ code: 'job_posting.not_found' }, { status: 404, statusText: 'Not Found' });
      await fixture.whenStable();

      expect(element.querySelector('h1')?.textContent).toBe('Posting not available');
      expect(element.querySelector('form')).toBeNull();
      expect(TestBed.inject(NotificationService).notifications()[0].message).toBe(
        'This posting does not exist.',
      );
    });
  });

  describe('in Polish', () => {
    it('shows the labels, status and hints in Polish', async () => {
      await open(testPosting({ requirements: [niceToHave] }));

      const { LanguageService } = await import('../../../../core/i18n/language.service');
      TestBed.inject(LanguageService).use('pl');
      await fixture.whenStable();

      expect(element.querySelector('label[for="title"]')?.textContent).toBe('Tytuł');
      expect(button('Opublikuj')?.disabled).toBe(true);
      expect(element.querySelector('#action-hint')?.textContent).toContain('wymaganie obowiązkowe');
      expect(element.querySelector('.meta')?.textContent).toContain('Szkic');
    });
  });
});
