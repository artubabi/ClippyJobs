import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import {
  PENDING,
  RETURN_URL,
  rememberPendingSignIn,
  spyOnBrowserLocation,
} from '../../../testing/sign-in';
import { translocoTesting } from '../../../testing/transloco-testing';
import { ApiError } from '../http/api-error';
import { errorInterceptor } from '../http/error.interceptor';
import { NotificationService } from '../notifications/notification.service';
import { AuthService, PENDING_SIGN_IN_STORAGE_KEY, TOKEN_STORAGE_KEY } from './auth.service';
import { codeChallenge } from './pkce';

describe('AuthService', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
    sessionStorage.clear();
  });

  function http() {
    return TestBed.inject(HttpTestingController);
  }

  async function signIn(service: AuthService, role: string | string[], lifetimeSeconds = 3600) {
    const token = fakeToken({ exp: secondsFromNow(lifetimeSeconds), role });
    rememberPendingSignIn();
    const completed = service.completeSignIn({ code: 'code-1', state: PENDING.state });
    http()
      .expectOne('/idp/connect/token')
      .flush({ access_token: token, token_type: 'Bearer', expires_in: lifetimeSeconds });
    await completed;
    return token;
  }

  it('starts signed out', () => {
    const service = TestBed.inject(AuthService);

    expect(service.isAuthenticated()).toBe(false);
    expect(service.roles()).toEqual([]);
    expect(service.accessToken()).toBeUndefined();
  });

  it('starts the sign-in with a challenge and remembers the verifier and the state', async () => {
    const replace = spyOnBrowserLocation();

    expect(await TestBed.inject(AuthService).startSignIn()).toBe(true);

    const pending = JSON.parse(sessionStorage.getItem(PENDING_SIGN_IN_STORAGE_KEY)!);
    const target = new URL(replace.mock.calls[0][0], location.origin);
    expect(target.pathname).toBe('/idp/connect/authorize');
    expect(Object.fromEntries(target.searchParams)).toEqual({
      response_type: 'code',
      client_id: 'clippyjobs-app',
      redirect_uri: `${location.origin}/auth/callback`,
      state: pending.state,
      code_challenge: await codeChallenge(pending.verifier),
      code_challenge_method: 'S256',
    });
    expect(target.href).not.toContain(pending.verifier);
  });

  it('does not start without the hash function of the browser', async () => {
    const replace = spyOnBrowserLocation();
    vi.stubGlobal('crypto', { getRandomValues: () => new Uint8Array(32) });

    expect(await TestBed.inject(AuthService).startSignIn()).toBe(false);

    expect(replace).not.toHaveBeenCalled();
    expect(sessionStorage.getItem(PENDING_SIGN_IN_STORAGE_KEY)).toBeNull();
  });

  it('continues only the authorization request this tab has started', () => {
    const service = TestBed.inject(AuthService);
    expect(service.isPendingRequest(RETURN_URL)).toBe(false);

    rememberPendingSignIn();

    expect(service.isPendingRequest(RETURN_URL)).toBe(true);
    expect(service.isPendingRequest(location.origin + RETURN_URL)).toBe(true);
  });

  it.each([
    undefined,
    '',
    'https://attacker.example/idp/connect/authorize?state=state-1',
    '//attacker.example/idp/connect/authorize?state=state-1',
    '/\\attacker.example/idp/connect/authorize?state=state-1',
    'javascript:alert(1)//idp/connect/authorize?state=state-1',
    '/idp/connect/authorize/../../other?state=state-1',
    '/idp/account/logout?state=state-1',
    '/careers?state=state-1',
    '/idp/connect/authorize',
    '/idp/connect/authorize?state=other',
  ])('refuses to continue at %s', (url) => {
    rememberPendingSignIn();

    expect(TestBed.inject(AuthService).isPendingRequest(url)).toBe(false);
  });

  it('sends the password as JSON and then continues the authorization request', async () => {
    const replace = spyOnBrowserLocation();

    const done = TestBed.inject(AuthService).signIn('anna', 'p+ss&w=rd é', RETURN_URL);
    const request = http().expectOne('/idp/account/login');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ login: 'anna', password: 'p+ss&w=rd é' });
    expect(replace).not.toHaveBeenCalled();
    request.flush(null, { status: 204, statusText: 'No Content' });
    await done;

    expect(replace).toHaveBeenCalledExactlyOnceWith(RETURN_URL);
  });

  it('stays on the page without a toast when the password is rejected', async () => {
    const replace = spyOnBrowserLocation();

    const done = TestBed.inject(AuthService).signIn('anna', 'wrong', RETURN_URL);
    http().expectOne('/idp/account/login').flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(done).rejects.toBeInstanceOf(ApiError);
    expect(replace).not.toHaveBeenCalled();
    expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
  });

  it('redeems the code once with the verifier and forgets it', async () => {
    rememberPendingSignIn();
    const service = TestBed.inject(AuthService);

    void service.completeSignIn({ code: 'code-1', state: 'state-1' });

    const request = http().expectOne('/idp/connect/token');
    expect(request.request.headers.get('Content-Type')).toBe('application/x-www-form-urlencoded');
    expect(Object.fromEntries(new URLSearchParams(request.request.body))).toEqual({
      grant_type: 'authorization_code',
      client_id: 'clippyjobs-app',
      redirect_uri: `${location.origin}/auth/callback`,
      code: 'code-1',
      code_verifier: 'verifier-1',
    });
    await expect(service.completeSignIn({ code: 'code-1', state: 'state-1' })).rejects.toThrow();
    http().expectNone('/idp/connect/token');
  });

  it.each([
    { code: 'code-1', state: 'other' },
    { code: 'code-1' },
    { state: 'state-1' },
    { error: 'access_denied', state: 'state-1' },
    { error: 'access_denied', code: 'code-1', state: 'state-1' },
  ])('refuses the callback %o without a request', async (params) => {
    rememberPendingSignIn();

    await expect(TestBed.inject(AuthService).completeSignIn(params)).rejects.toThrow();

    http().expectNone('/idp/connect/token');
    expect(sessionStorage.getItem(PENDING_SIGN_IN_STORAGE_KEY)).toBeNull();
  });

  it('refuses a callback when no sign-in was started here', async () => {
    await expect(
      TestBed.inject(AuthService).completeSignIn({ code: 'code-1', state: 'state-1' }),
    ).rejects.toThrow();
    http().expectNone('/idp/connect/token');
  });

  it('signs in with the returned token and exposes its role', async () => {
    const service = TestBed.inject(AuthService);

    const token = await signIn(service, 'Recruiter');

    expect(service.isAuthenticated()).toBe(true);
    expect(service.accessToken()).toBe(token);
    expect(service.roles()).toEqual(['Recruiter']);
    expect(service.hasRole('Recruiter')).toBe(true);
    expect(service.hasRole('Agent')).toBe(false);
  });

  it('reads several roles from an array claim', async () => {
    const service = TestBed.inject(AuthService);

    await signIn(service, ['Recruiter', 'Auditor']);

    expect(service.roles()).toEqual(['Recruiter', 'Auditor']);
  });

  it('keeps the token in sessionStorage and never in localStorage', async () => {
    const service = TestBed.inject(AuthService);

    const token = await signIn(service, 'Recruiter');

    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBe(token);
    expect(localStorage.length).toBe(0);
  });

  it('stays signed out when the code is refused', async () => {
    const service = TestBed.inject(AuthService);
    rememberPendingSignIn();

    const done = service.completeSignIn({ code: 'used', state: 'state-1' });
    http()
      .expectOne('/idp/connect/token')
      .flush({ error: 'invalid_grant' }, { status: 400, statusText: 'Bad Request' });

    await expect(done).rejects.toBeInstanceOf(ApiError);
    expect(service.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  it('signs out when the token expires', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });
    const service = TestBed.inject(AuthService);
    await signIn(service, 'Recruiter', 60);

    const navigate = openPage('/recruiter');

    vi.advanceTimersByTime(59_000);
    expect(service.isAuthenticated()).toBe(true);

    vi.advanceTimersByTime(2_000);
    expect(service.isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
    expect(navigate).toHaveBeenCalledExactlyOnceWith('/login');
    // It would end a newer session of another tab.
    http().expectNone('/idp/account/logout');
  });

  it('signs out and clears the stored token on logout', async () => {
    const service = TestBed.inject(AuthService);
    await signIn(service, 'Recruiter');

    void service.logout();

    expect(service.isAuthenticated()).toBe(false);
    expect(service.hasRole('Recruiter')).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });

  function openPage(url: string) {
    const router = TestBed.inject(Router);
    vi.spyOn(router, 'url', 'get').mockReturnValue(url);
    return vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  }

  function answerSignOut(status = 204) {
    http().expectOne('/idp/account/logout').flush(null, { status, statusText: 'x' });
  }

  it.each(['/recruiter/pipeline', '/auditor/fairness-audits/a-1'])(
    'opens the login page on logout from %s only after the session has ended',
    async (url) => {
      const navigate = openPage(url);

      const done = TestBed.inject(AuthService).logout();
      expect(navigate).not.toHaveBeenCalled();
      answerSignOut();
      await done;

      expect(navigate).toHaveBeenCalledExactlyOnceWith('/login');
      expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
    },
  );

  it('does not navigate on logout outside the protected areas', async () => {
    const navigate = openPage('/careers');

    const done = TestBed.inject(AuthService).logout();
    answerSignOut();
    await done;

    expect(navigate).not.toHaveBeenCalled();
  });

  it('ends the session once when several requests fail together', async () => {
    const service = TestBed.inject(AuthService);

    const done = Promise.all([service.logout(), service.logout()]);
    answerSignOut();
    await done;

    const again = service.logout();
    answerSignOut();
    await again;
  });

  it('drops the token, warns and opens the public page when the sign-out fails', async () => {
    const service = TestBed.inject(AuthService);
    await signIn(service, 'Recruiter');
    const navigate = openPage('/recruiter');

    const done = service.logout();
    answerSignOut(502);
    await done;

    expect(service.isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledExactlyOnceWith('/careers');
    const messages = TestBed.inject(NotificationService).notifications();
    expect(messages.length).toBe(1);
    expect(messages[0].message).toContain('the server did not confirm it');
  });

  it('does not wait forever for the sign-out', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const navigate = openPage('/recruiter');

    const done = TestBed.inject(AuthService).logout();
    await vi.advanceTimersByTimeAsync(5_000);
    await done;

    expect(navigate).toHaveBeenCalledWith('/careers');
  });

  it('starts a new sign-in only after the running sign-out', async () => {
    const service = TestBed.inject(AuthService);
    const replace = spyOnBrowserLocation();

    const signedOut = service.logout();
    const started = service.startSignIn();
    await Promise.resolve();
    expect(replace).not.toHaveBeenCalled();
    answerSignOut();
    await Promise.all([signedOut, started]);

    expect(replace).toHaveBeenCalledOnce();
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
