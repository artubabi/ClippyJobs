import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { translocoTesting } from '../testing/transloco-testing';
import { routes } from './app.routes';

describe('routes', () => {
  let harness: RouterTestingHarness;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [provideRouter(routes, withComponentInputBinding())],
    });
    harness = await RouterTestingHarness.create();
  });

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
});
