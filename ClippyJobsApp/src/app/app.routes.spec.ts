import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { fakeToken, secondsFromNow } from '../testing/fake-token';
import { spyOnBrowserLocation } from '../testing/sign-in';
import { translocoTesting } from '../testing/transloco-testing';
import { TOKEN_STORAGE_KEY } from './core/auth/auth.service';
import { routes } from './app.routes';

describe('routes', () => {
  let harness: RouterTestingHarness;

  function signInWithRole(role: string) {
    sessionStorage.setItem(TOKEN_STORAGE_KEY, fakeToken({ exp: secondsFromNow(3600), role }));
  }

  beforeEach(async () => {
    sessionStorage.clear();
    signInWithRole('Recruiter');
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter(routes, withComponentInputBinding()),
      ],
    });
    spyOnBrowserLocation();
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => sessionStorage.clear());

  function text(selector: string) {
    return (harness.routeNativeElement as HTMLElement).querySelector(selector)?.textContent?.trim();
  }

  it('redirects the root to the careers area', async () => {
    await harness.navigateByUrl('/');

    expect(TestBed.inject(Router).url).toBe('/careers');
  });

  it('renders the public layout with the open positions page under /careers', async () => {
    await harness.navigateByUrl('/careers');

    expect(text('app-public-layout header')).toContain('ClippyJobs');
    expect(text('app-public-layout app-careers-list h1')).toBe('Open positions');
    TestBed.inject(HttpTestingController).expectOne('/api/public/job-postings');
  });

  it('renders the posting page under /careers/:id and loads the posting', async () => {
    await harness.navigateByUrl('/careers/abc-123');

    TestBed.inject(HttpTestingController).expectOne('/api/public/job-postings/abc-123');
    expect(
      (harness.routeNativeElement as HTMLElement).querySelector('app-posting-detail'),
    ).not.toBeNull();
  });

  it('renders the apply page under /careers/:id/apply and loads the posting and the CVs', async () => {
    await harness.navigateByUrl('/careers/abc-123/apply');

    const controller = TestBed.inject(HttpTestingController);
    controller.expectOne('/api/public/job-postings/abc-123');
    controller.expectOne('/api/public/cvs?jobPostingId=abc-123');
    expect((harness.routeNativeElement as HTMLElement).querySelector('app-apply')).not.toBeNull();
  });

  it('sends a visitor who opens the success page directly back to the posting', async () => {
    await harness.navigateByUrl('/careers/abc-123/apply/done');
    await harness.fixture.whenStable();

    expect(TestBed.inject(Router).url).toBe('/careers/abc-123');
    TestBed.inject(HttpTestingController).expectOne('/api/public/job-postings/abc-123');
  });

  it('keeps the open positions navigation entry active on the posting page', async () => {
    await harness.navigateByUrl('/careers/abc-123');

    expect(text('app-public-layout nav a.active')).toBe('Open positions');
    TestBed.inject(HttpTestingController).expectOne('/api/public/job-postings/abc-123');
  });

  it('renders the recruiter layout with its dashboard under /recruiter', async () => {
    await harness.navigateByUrl('/recruiter');

    expect(text('app-recruiter-layout nav')).toContain('Job postings');
    expect(text('app-recruiter-layout nav a.active')).toBe('Dashboard');
    expect(text('app-recruiter-layout app-dashboard h1')).toBe('Dashboard');
    TestBed.inject(HttpTestingController).expectOne('/api/dashboard');
  });

  it.each([
    ['/recruiter/pipeline', 'Pipeline'],
    ['/recruiter/screening', 'Screening'],
  ])('renders the page at %s', async (url, title) => {
    await harness.navigateByUrl(url);

    expect(text('app-recruiter-layout h1')).toBe(title);
  });

  it('renders the job postings list under /recruiter/job-postings', async () => {
    await harness.navigateByUrl('/recruiter/job-postings');

    expect(text('app-recruiter-layout app-job-postings-list h1')).toBe('Job postings');
    TestBed.inject(HttpTestingController).expectOne('/api/job-postings');
  });

  it('renders the editor for a new posting under /recruiter/job-postings/new', async () => {
    await harness.navigateByUrl('/recruiter/job-postings/new');

    expect(text('app-job-posting-editor h1')).toBe('New posting');
  });

  it('opens the editor of an existing posting and loads it', async () => {
    await harness.navigateByUrl('/recruiter/job-postings/abc-123');

    TestBed.inject(HttpTestingController).expectOne('/api/job-postings/abc-123');
    expect(
      (harness.routeNativeElement as HTMLElement).querySelector('app-job-posting-editor'),
    ).not.toBeNull();
  });

  it('keeps the job postings navigation entry active in the editor', async () => {
    await harness.navigateByUrl('/recruiter/job-postings/new');

    expect(text('app-recruiter-layout nav a.active')).toBe('Job postings');
  });

  it.each(['/unknown', '/careers/a/b/c/d', '/recruiter/unknown', '/recruiter/fairness-audits'])(
    'shows the not-found page for %s',
    async (url) => {
      await harness.navigateByUrl(url);

      expect(text('app-not-found h1')).toBe('Page not found');
    },
  );

  describe('when signed out', () => {
    beforeEach(() => sessionStorage.clear());

    it.each(['/recruiter', '/recruiter/pipeline', '/auditor', '/auditor/fairness-audits/a-1'])(
      'sends %s to the login page',
      async (url) => {
        await harness.navigateByUrl(url);

        expect(TestBed.inject(Router).url).toBe('/login');
        expect(text('app-login h1')).toBe('Sign in');
      },
    );

    it.each(['/login', '/recruiter/login'])('opens the login page at %s', async (url) => {
      await harness.navigateByUrl(url);

      expect(TestBed.inject(Router).url).toBe('/login');
      expect(text('app-login h1')).toBe('Sign in');
    });

    it('opens the callback of the sign-in', async () => {
      await harness.navigateByUrl('/auth/callback?code=x&state=y');

      expect(text('app-callback h1')).toBe('Sign in');
    });

    it('leaves the public area open', async () => {
      await harness.navigateByUrl('/careers');

      expect(text('app-public-layout h1')).toBe('Open positions');
    });
  });

  describe('when signed in as an auditor', () => {
    beforeEach(() => {
      sessionStorage.clear();
      signInWithRole('Auditor');
    });

    it('renders the auditor layout with the audits under /auditor', async () => {
      await harness.navigateByUrl('/auditor');

      expect(text('app-auditor-layout header')).toContain('Auditor panel');
      expect(text('app-auditor-layout app-fairness-list h1')).toBe('Fairness audits');
      TestBed.inject(HttpTestingController).expectOne('/api/fairness-audits');
    });

    it('opens the report of an audit', async () => {
      await harness.navigateByUrl('/auditor/fairness-audits/a-1');

      TestBed.inject(HttpTestingController).expectOne('/api/fairness-audits/a-1');
    });

    it.each(['/recruiter', '/recruiter/pipeline'])('sends %s to the auditor area', async (url) => {
      await harness.navigateByUrl(url);

      expect(TestBed.inject(Router).url).toBe('/auditor');
    });
  });

  it('sends a recruiter from the auditor area to the recruiter area', async () => {
    await harness.navigateByUrl('/auditor');

    expect(TestBed.inject(Router).url).toBe('/recruiter');
  });

  describe('when signed in without a role of this app', () => {
    it('sends the recruiter area to the login page', async () => {
      sessionStorage.clear();
      signInWithRole('Agent');

      await harness.navigateByUrl('/recruiter/pipeline');

      expect(TestBed.inject(Router).url).toBe('/login');
    });
  });
});
