import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PartialMatchRouteSnapshot, Route, Router, UrlTree, provideRouter } from '@angular/router';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { translocoTesting } from '../../../testing/transloco-testing';
import { TOKEN_STORAGE_KEY } from './auth.service';
import { roleGuard } from './role.guard';

describe('roleGuard', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => sessionStorage.clear());

  function runGuard(role = 'Recruiter') {
    return TestBed.runInInjectionContext(() =>
      roleGuard(role)({} as Route, [], {} as PartialMatchRouteSnapshot),
    );
  }

  function signInWith(role: string | string[] | undefined) {
    sessionStorage.setItem(
      TOKEN_STORAGE_KEY,
      fakeToken({ exp: secondsFromNow(3600), ...(role ? { role } : {}) }),
    );
  }

  function redirectTarget(result: unknown) {
    expect(result).toBeInstanceOf(UrlTree);
    return TestBed.inject(Router).serializeUrl(result as UrlTree);
  }

  it('allows a signed-in recruiter', () => {
    signInWith('Recruiter');

    expect(runGuard()).toBe(true);
  });

  it('allows a signed-in auditor', () => {
    signInWith('Auditor');

    expect(runGuard('Auditor')).toBe(true);
  });

  it('allows a user with both roles in both areas', () => {
    signInWith(['Recruiter', 'Auditor']);

    expect(runGuard('Recruiter')).toBe(true);
    expect(runGuard('Auditor')).toBe(true);
  });

  it.each([
    ['Auditor', 'Recruiter', '/auditor'],
    ['Recruiter', 'Auditor', '/recruiter'],
  ])('sends a signed-in %s from the %s area to %s', (own, area, home) => {
    signInWith(own);

    expect(redirectTarget(runGuard(area))).toBe(home);
  });

  it('sends an anonymous visitor to the login page', () => {
    expect(redirectTarget(runGuard())).toBe('/login');
  });

  it('sends a signed-in user without an area of their own to the login page', () => {
    signInWith('Agent');

    expect(redirectTarget(runGuard())).toBe('/login');
  });

  it('sends a signed-in user without any role to the login page', () => {
    signInWith(undefined);

    expect(redirectTarget(runGuard())).toBe('/login');
  });
});
