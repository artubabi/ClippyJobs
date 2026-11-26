import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PartialMatchRouteSnapshot, Route, Router, UrlTree, provideRouter } from '@angular/router';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { TOKEN_STORAGE_KEY } from './auth.service';
import { recruiterGuard } from './recruiter.guard';

describe('recruiterGuard', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => sessionStorage.clear());

  function runGuard() {
    return TestBed.runInInjectionContext(() =>
      recruiterGuard({} as Route, [], {} as PartialMatchRouteSnapshot),
    );
  }

  function signInWith(role: string | undefined) {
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

  it('sends an anonymous visitor to the login page', () => {
    expect(redirectTarget(runGuard())).toBe('/recruiter/login');
  });

  it('sends a signed-in user without the recruiter role to the login page', () => {
    signInWith('Agent');

    expect(redirectTarget(runGuard())).toBe('/recruiter/login');
  });

  it('sends a signed-in user without any role to the login page', () => {
    signInWith(undefined);

    expect(redirectTarget(runGuard())).toBe('/recruiter/login');
  });
});
