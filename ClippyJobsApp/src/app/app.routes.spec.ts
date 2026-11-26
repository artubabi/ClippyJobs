import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { fakeToken, secondsFromNow } from '../testing/fake-token';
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
    expect(text('app-public-layout h1')).toBe('Open positions');
  });

  it('renders the recruiter layout with its dashboard under /recruiter', async () => {
    await harness.navigateByUrl('/recruiter');

    expect(text('app-recruiter-layout nav')).toContain('Job postings');
    expect(text('app-recruiter-layout h1')).toBe('Recruiter panel');
  });

  it.each([
    ['/recruiter/job-postings', 'Job postings'],
    ['/recruiter/pipeline', 'Pipeline'],
    ['/recruiter/screening', 'Screening'],
    ['/recruiter/fairness-audits', 'Fairness audits'],
  ])('renders a placeholder page at %s', async (url, title) => {
    await harness.navigateByUrl(url);

    expect(text('app-recruiter-layout h1')).toBe(title);
  });

  it.each(['/unknown', '/careers/unknown', '/recruiter/unknown'])(
    'shows the not-found page for %s',
    async (url) => {
      await harness.navigateByUrl(url);

      expect(text('app-not-found h1')).toBe('Page not found');
    },
  );

  describe('when signed out', () => {
    beforeEach(() => sessionStorage.clear());

    it.each(['/recruiter', '/recruiter/pipeline', '/recruiter/unknown'])(
      'sends %s to the login page',
      async (url) => {
        await harness.navigateByUrl(url);

        expect(TestBed.inject(Router).url).toBe('/recruiter/login');
        expect(text('app-login h1')).toBe('Sign in');
      },
    );

    it('keeps the login page reachable', async () => {
      await harness.navigateByUrl('/recruiter/login');

      expect(TestBed.inject(Router).url).toBe('/recruiter/login');
      expect(text('app-login h1')).toBe('Sign in');
    });

    it('leaves the public area open', async () => {
      await harness.navigateByUrl('/careers');

      expect(text('app-public-layout h1')).toBe('Open positions');
    });
  });

  describe('when signed in without the recruiter role', () => {
    it('sends the recruiter area to the login page', async () => {
      sessionStorage.clear();
      signInWithRole('Agent');

      await harness.navigateByUrl('/recruiter/pipeline');

      expect(TestBed.inject(Router).url).toBe('/recruiter/login');
    });
  });
});
