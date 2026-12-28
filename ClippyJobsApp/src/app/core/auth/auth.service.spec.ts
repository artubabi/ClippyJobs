import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { AuthService, TOKEN_STORAGE_KEY } from './auth.service';

describe('AuthService', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    sessionStorage.clear();
  });

  function signIn(service: AuthService, role: string | string[], lifetimeSeconds = 3600) {
    const token = fakeToken({ exp: secondsFromNow(lifetimeSeconds), role });
    service.login('anna', 'secret').subscribe();
    TestBed.inject(HttpTestingController)
      .expectOne('/idp/connect/token')
      .flush({ access_token: token, token_type: 'Bearer', expires_in: lifetimeSeconds });
    return token;
  }

  it('starts signed out', () => {
    const service = TestBed.inject(AuthService);

    expect(service.isAuthenticated()).toBe(false);
    expect(service.roles()).toEqual([]);
    expect(service.accessToken()).toBeUndefined();
  });

  it('requests a token with the password grant as a form post', () => {
    const service = TestBed.inject(AuthService);

    service.login('anna', 'p+ss&w=rd é').subscribe();

    const request = TestBed.inject(HttpTestingController).expectOne('/idp/connect/token');
    expect(request.request.method).toBe('POST');
    expect(request.request.headers.get('Content-Type')).toBe('application/x-www-form-urlencoded');
    expect(request.request.body).toBe(
      'grant_type=password&username=anna&password=p%2Bss%26w%3Drd+%C3%A9',
    );
  });

  it('signs in with the returned token and exposes its role', () => {
    const service = TestBed.inject(AuthService);

    const token = signIn(service, 'Recruiter');

    expect(service.isAuthenticated()).toBe(true);
    expect(service.accessToken()).toBe(token);
    expect(service.roles()).toEqual(['Recruiter']);
    expect(service.hasRole('Recruiter')).toBe(true);
    expect(service.hasRole('Agent')).toBe(false);
  });

  it('reads several roles from an array claim', () => {
    const service = TestBed.inject(AuthService);

    signIn(service, ['Recruiter', 'Auditor']);

    expect(service.roles()).toEqual(['Recruiter', 'Auditor']);
  });

  it('keeps the token in sessionStorage and never in localStorage', () => {
    const service = TestBed.inject(AuthService);

    const token = signIn(service, 'Recruiter');

    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBe(token);
    expect(localStorage.length).toBe(0);
  });

  it('stays signed out and keeps the error when the credentials are rejected', () => {
    const service = TestBed.inject(AuthService);
    let error: unknown;

    service.login('anna', 'wrong').subscribe({ error: (e: unknown) => (error = e) });
    TestBed.inject(HttpTestingController)
      .expectOne('/idp/connect/token')
      .flush({ error: 'invalid_grant' }, { status: 400, statusText: 'Bad Request' });

    expect(error).toBeInstanceOf(HttpErrorResponse);
    expect(service.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  it('signs out when the token expires', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });
    const service = TestBed.inject(AuthService);
    signIn(service, 'Recruiter', 60);

    vi.advanceTimersByTime(59_000);
    expect(service.isAuthenticated()).toBe(true);

    vi.advanceTimersByTime(2_000);
    expect(service.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  it('signs out and clears the stored token on logout', () => {
    const service = TestBed.inject(AuthService);
    signIn(service, 'Recruiter');

    service.logout();

    expect(service.isAuthenticated()).toBe(false);
    expect(service.hasRole('Recruiter')).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  it('goes to the login page on logout from the recruiter area', () => {
    const service = TestBed.inject(AuthService);
    const router = TestBed.inject(Router);
    vi.spyOn(router, 'url', 'get').mockReturnValue('/recruiter/pipeline');
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);

    service.logout();

    expect(navigate).toHaveBeenCalledWith('/login');
  });

  it('goes to the login page on logout from the auditor area', () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    vi.spyOn(router, 'url', 'get').mockReturnValue('/auditor/fairness-audits/a-1');

    TestBed.inject(AuthService).logout();

    expect(navigate).toHaveBeenCalledWith('/login');
  });

  it('does not navigate on logout outside the recruiter area', () => {
    const service = TestBed.inject(AuthService);
    const router = TestBed.inject(Router);
    vi.spyOn(router, 'url', 'get').mockReturnValue('/careers');
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);

    service.logout();

    expect(navigate).not.toHaveBeenCalled();
  });

  it('restores a valid token from sessionStorage', () => {
    sessionStorage.setItem(
      TOKEN_STORAGE_KEY,
      fakeToken({ exp: secondsFromNow(600), role: 'Recruiter' }),
    );

    const service = TestBed.inject(AuthService);

    expect(service.isAuthenticated()).toBe(true);
    expect(service.hasRole('Recruiter')).toBe(true);
  });

  it('ignores and removes an expired stored token', () => {
    sessionStorage.setItem(
      TOKEN_STORAGE_KEY,
      fakeToken({ exp: secondsFromNow(-10), role: 'Recruiter' }),
    );

    const service = TestBed.inject(AuthService);

    expect(service.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  it.each(['garbage', 'a.b.c', 'a..c'])(
    'ignores and removes the malformed stored token %s',
    (stored) => {
      sessionStorage.setItem(TOKEN_STORAGE_KEY, stored);

      const service = TestBed.inject(AuthService);

      expect(service.isAuthenticated()).toBe(false);
      expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
    },
  );
});
