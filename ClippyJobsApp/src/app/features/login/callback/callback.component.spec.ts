import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, provideRouter } from '@angular/router';
import { TOKEN_STORAGE_KEY } from '../../../core/auth/auth.service';
import { errorInterceptor } from '../../../core/http/error.interceptor';
import { fakeToken, secondsFromNow } from '../../../../testing/fake-token';
import { rememberPendingSignIn, settle } from '../../../../testing/sign-in';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { CallbackComponent } from './callback.component';

describe('CallbackComponent', () => {
  let fixture: ComponentFixture<CallbackComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    sessionStorage.clear();
    rememberPendingSignIn();
  });

  afterEach(() => sessionStorage.clear());

  async function open(queryParams: Record<string, string> = { code: 'code-1', state: 'state-1' }) {
    await TestBed.configureTestingModule({
      imports: [CallbackComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParams } } },
      ],
    }).compileComponents();
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(CallbackComponent);
    element = fixture.nativeElement as HTMLElement;
    await settle(fixture);
  }

  async function answerToken(role: string | string[]) {
    const token = fakeToken({ exp: secondsFromNow(3600), role });
    controller.expectOne('/idp/connect/token').flush({ access_token: token });
    await settle(fixture);
  }

  function errorText() {
    return element.querySelector('[role="alert"]')?.textContent;
  }

  it('shows progress while the code is redeemed', async () => {
    await open();

    expect(element.querySelector('[role="status"]')?.textContent).toBe('Signing in…');
    expect(errorText()).toBeUndefined();
    controller.expectOne('/idp/connect/token');
  });

  it.each([
    ['Recruiter', '/recruiter'],
    ['Auditor', '/auditor'],
    [['Auditor', 'Recruiter'], '/recruiter'],
  ])('opens the area of %s in place of the callback', async (role, home) => {
    await open();
    await answerToken(role);

    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).not.toBeNull();
    expect(navigate).toHaveBeenCalledExactlyOnceWith(home, { replaceUrl: true });
  });

  it('ends the session of an account without a role of this app before it offers a new sign-in', async () => {
    await open();
    await answerToken('Agent');

    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
    expect(element.querySelector('main a')).toBeNull();
    controller
      .expectOne('/idp/account/logout')
      .flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);

    expect(errorText()).toContain('This account has no access to ClippyJobs.');
    expect(element.querySelector('main a')?.getAttribute('href')).toBe('/login');
    expect(navigate).not.toHaveBeenCalled();
  });

  it.each<Record<string, string>>([
    { error: 'access_denied', state: 'state-1' },
    { code: 'code-1', state: 'other' },
    { code: 'code-1' },
  ])('shows a message with a link for the parameters %o and does not try again', async (params) => {
    await open(params);

    expect(errorText()).toBe('The sign-in was not completed. Sign in again.');
    expect(element.querySelector('main a')?.getAttribute('href')).toBe('/login');
    controller.expectNone('/idp/connect/token');
    expect(navigate).not.toHaveBeenCalled();
  });

  it.each([
    [400, 'The sign-in was not completed. Sign in again.'],
    [429, 'Too many requests. Please try again later.'],
    [502, 'Something went wrong'],
  ])('shows a message when the code is answered with %i', async (status, message) => {
    await open();
    controller.expectOne('/idp/connect/token').flush(null, { status, statusText: 'x' });
    await settle(fixture);

    expect(errorText()).toBe(message);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
  });
});
