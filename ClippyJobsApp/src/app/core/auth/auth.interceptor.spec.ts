import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { translocoTesting } from '../../../testing/transloco-testing';
import { errorInterceptor } from '../http/error.interceptor';
import { authInterceptor } from './auth.interceptor';
import { AuthService, TOKEN_STORAGE_KEY } from './auth.service';

describe('authInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  const token = fakeToken({ exp: secondsFromNow(3600), role: 'Recruiter' });

  function configure(signedIn: boolean) {
    sessionStorage.clear();
    if (signedIn) {
      sessionStorage.setItem(TOKEN_STORAGE_KEY, token);
    }
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([authInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  }

  afterEach(() => sessionStorage.clear());

  it('adds the bearer token to API calls', () => {
    configure(true);

    http.get('/api/me').subscribe();

    expect(controller.expectOne('/api/me').request.headers.get('Authorization')).toBe(
      `Bearer ${token}`,
    );
  });

  it('does not add the token to public API calls', () => {
    configure(true);

    http.get('/api/public/job-postings').subscribe();

    expect(
      controller.expectOne('/api/public/job-postings').request.headers.has('Authorization'),
    ).toBe(false);
  });

  it.each(['/i18n/en.json', '/idp/connect/token'])('does not add the token to %s', (url) => {
    configure(true);

    http.get(url).subscribe();

    expect(controller.expectOne(url).request.headers.has('Authorization')).toBe(false);
  });

  it('sends API calls without a header when signed out', () => {
    configure(false);

    http.get('/api/me').subscribe();

    expect(controller.expectOne('/api/me').request.headers.has('Authorization')).toBe(false);
  });

  it('signs out when the API answers 401', () => {
    configure(true);
    const logout = vi.spyOn(TestBed.inject(AuthService), 'logout').mockResolvedValue();

    http.get('/api/me').subscribe({ error: () => undefined });
    controller
      .expectOne('/api/me')
      .flush({ code: 'auth.unauthenticated' }, { status: 401, statusText: 'Unauthorized' });

    expect(logout).toHaveBeenCalledOnce();
  });

  it('keeps the session when a 401 answers a request with an older token', () => {
    configure(true);
    const auth = TestBed.inject(AuthService);
    const logout = vi.spyOn(auth, 'logout').mockResolvedValue();

    http.get('/api/me').subscribe({ error: () => undefined });
    vi.spyOn(auth, 'accessToken').mockReturnValue('newer');
    controller
      .expectOne('/api/me')
      .flush({ code: 'auth.unauthenticated' }, { status: 401, statusText: 'Unauthorized' });

    expect(logout).not.toHaveBeenCalled();
  });

  it('keeps the session when the API answers 403', () => {
    configure(true);
    const logout = vi.spyOn(TestBed.inject(AuthService), 'logout').mockResolvedValue();

    http.get('/api/me').subscribe({ error: () => undefined });
    controller
      .expectOne('/api/me')
      .flush({ code: 'auth.forbidden' }, { status: 403, statusText: 'Forbidden' });

    expect(logout).not.toHaveBeenCalled();
  });
});
