import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { TOKEN_STORAGE_KEY } from '../../core/auth/auth.service';
import { errorInterceptor } from '../../core/http/error.interceptor';
import { NotificationService } from '../../core/notifications/notification.service';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { translocoTesting } from '../../../testing/transloco-testing';
import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  let fixture: ComponentFixture<LoginComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    sessionStorage.clear();
    await TestBed.configureTestingModule({
      imports: [LoginComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
      ],
    }).compileComponents();
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(LoginComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => sessionStorage.clear());

  function type(id: string, value: string) {
    const input = element.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  async function submit(login: string, password: string) {
    type('login', login);
    type('password', password);
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  function submitButton() {
    return element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
  }

  function errorText() {
    return element.querySelector('[role="alert"]')?.textContent?.trim();
  }

  it('renders a labelled form with credential autocomplete hints', () => {
    expect(element.querySelector('h1')?.textContent).toBe('Sign in');
    expect(element.querySelector('label[for="login"]')?.textContent).toBe('Login');
    expect(element.querySelector('label[for="password"]')?.textContent).toBe('Password');
    expect(element.querySelector('#login')?.getAttribute('autocomplete')).toBe('username');
    expect(element.querySelector('#password')?.getAttribute('autocomplete')).toBe(
      'current-password',
    );
    expect(element.querySelector('#password')?.getAttribute('type')).toBe('password');
  });

  it('asks for both fields without calling the server', async () => {
    await submit('anna', '');

    expect(errorText()).toBe('Enter your login and password.');
    controller.expectNone('/idp/connect/token');
  });

  it('signs in and opens the recruiter area', async () => {
    await submit('anna', 'secret');

    const request = controller.expectOne('/idp/connect/token');
    expect(request.request.body.toString()).toBe(
      'grant_type=password&username=anna&password=secret',
    );
    request.flush({ access_token: fakeToken({ exp: secondsFromNow(3600), role: 'Recruiter' }) });
    await fixture.whenStable();

    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).not.toBeNull();
    expect(navigate).toHaveBeenCalledWith('/recruiter');
  });

  it('opens the auditor area for an auditor', async () => {
    await submit('eve', 'secret');
    controller
      .expectOne('/idp/connect/token')
      .flush({ access_token: fakeToken({ exp: secondsFromNow(3600), role: 'Auditor' }) });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/auditor');
  });

  it('opens the recruiter area for a user with both roles', async () => {
    await submit('anna', 'secret');
    const token = fakeToken({ exp: secondsFromNow(3600), role: ['Auditor', 'Recruiter'] });
    controller.expectOne('/idp/connect/token').flush({ access_token: token });
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith('/recruiter');
  });

  it('refuses an account without a role of this app and drops its token', async () => {
    await submit('svc', 'secret');
    controller
      .expectOne('/idp/connect/token')
      .flush({ access_token: fakeToken({ exp: secondsFromNow(3600), role: 'Agent' }) });
    await fixture.whenStable();

    expect(errorText()).toContain('This account has no access to ClippyJobs.');
    expect(submitButton().disabled).toBe(false);
    expect(sessionStorage.getItem(TOKEN_STORAGE_KEY)).toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('disables the button while signing in', async () => {
    await submit('anna', 'secret');
    fixture.detectChanges();

    const button = submitButton();
    expect(button.disabled).toBe(true);
    expect(button.textContent?.trim()).toBe('Signing in…');
    controller.expectOne('/idp/connect/token');
  });

  it('shows one generic message for rejected credentials and no toast', async () => {
    await submit('anna', 'wrong');
    controller
      .expectOne('/idp/connect/token')
      .flush({ error: 'invalid_grant' }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();

    expect(errorText()).toBe('The login or password is incorrect. Check both and try again.');
    expect(submitButton().disabled).toBe(false);
    expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('shows the rate limit message when the IdP throttles the request', async () => {
    await submit('anna', 'secret');
    controller
      .expectOne('/idp/connect/token')
      .flush({ code: 'rate_limit.exceeded' }, { status: 429, statusText: 'Too Many Requests' });
    await fixture.whenStable();

    expect(errorText()).toBe('Too many requests. Please try again later.');
  });

  it('shows the generic error for a server failure', async () => {
    await submit('anna', 'secret');
    controller
      .expectOne('/idp/connect/token')
      .flush('boom', { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(errorText()).toBe('Something went wrong');
    expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
  });

  it('translates the page to Polish', async () => {
    (element.querySelectorAll('app-language-switcher button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(element.querySelector('h1')?.textContent).toBe('Zaloguj się');
    expect(element.querySelector('label[for="password"]')?.textContent).toBe('Hasło');
  });
});
