import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { errorInterceptor } from '../../core/http/error.interceptor';
import { NotificationService } from '../../core/notifications/notification.service';
import {
  RETURN_URL,
  rememberPendingSignIn,
  settle,
  spyOnBrowserLocation,
} from '../../../testing/sign-in';
import { translocoTesting } from '../../../testing/transloco-testing';
import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  let fixture: ComponentFixture<LoginComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;
  let replace: ReturnType<typeof spyOnBrowserLocation>;

  beforeEach(() => sessionStorage.clear());

  afterEach(() => {
    vi.unstubAllGlobals();
    sessionStorage.clear();
  });

  async function open(returnUrl?: string) {
    await TestBed.configureTestingModule({
      imports: [LoginComponent, translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { queryParamMap: convertToParamMap(returnUrl ? { returnUrl } : {}) },
          },
        },
      ],
    }).compileComponents();
    replace = spyOnBrowserLocation();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(LoginComponent);
    element = fixture.nativeElement as HTMLElement;
    await settle(fixture);
  }

  async function openForm() {
    rememberPendingSignIn();
    await open(RETURN_URL);
  }

  function type(id: string, value: string) {
    const input = element.querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  async function submit(login: string, password: string) {
    type('login', login);
    type('password', password);
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await settle(fixture);
  }

  function submitButton() {
    return element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
  }

  function errorText() {
    return element.querySelector('[role="alert"]')?.textContent?.trim();
  }

  it('renders a labelled form with credential autocomplete hints', async () => {
    await openForm();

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
    await openForm();
    await submit('anna', '');

    expect(errorText()).toBe('Enter your login and password.');
    controller.expectNone('/idp/account/login');
  });

  it('checks the password and then continues the authorization request', async () => {
    await openForm();
    await submit('anna', 'secret');

    controller
      .expectOne('/idp/account/login')
      .flush(null, { status: 204, statusText: 'No Content' });
    await settle(fixture);

    expect(replace).toHaveBeenCalledExactlyOnceWith(RETURN_URL);
    expect(submitButton().disabled).toBe(true);
  });

  it.each([undefined, 'https://attacker.example/', '/idp/connect/authorize?state=other'])(
    'starts the sign-in itself when it is opened with the return address %s',
    async (returnUrl) => {
      rememberPendingSignIn();
      await open(returnUrl);
      await vi.waitFor(() => expect(replace).toHaveBeenCalledOnce());

      expect(replace.mock.calls[0][0]).toMatch(/^\/idp\/connect\/authorize\?/);
      expect(element.querySelector('form')).toBeNull();
      expect(element.querySelector('[role="status"]')?.textContent).toBe('Opening the sign-in…');
    },
  );

  it('explains when the browser cannot sign in at this address', async () => {
    vi.stubGlobal('crypto', {});
    await open();
    await settle(fixture);

    expect(errorText()).toContain('Open ClippyJobs over HTTPS');
    expect(replace).not.toHaveBeenCalled();
  });

  it('disables the button while signing in', async () => {
    await openForm();
    await submit('anna', 'secret');
    fixture.detectChanges();

    const button = submitButton();
    expect(button.disabled).toBe(true);
    expect(button.textContent?.trim()).toBe('Signing in…');
    controller.expectOne('/idp/account/login');
  });

  it('shows one generic message for rejected credentials and no toast', async () => {
    await openForm();
    await submit('anna', 'wrong');
    controller
      .expectOne('/idp/account/login')
      .flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle(fixture);

    expect(errorText()).toBe('The login or password is incorrect. Check both and try again.');
    expect(submitButton().disabled).toBe(false);
    expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
    expect(replace).not.toHaveBeenCalled();
  });

  it('shows the rate limit message when the IdP throttles the request', async () => {
    await openForm();
    await submit('anna', 'secret');
    controller
      .expectOne('/idp/account/login')
      .flush({ code: 'rate_limit.exceeded' }, { status: 429, statusText: 'Too Many Requests' });
    await settle(fixture);

    expect(errorText()).toBe('Too many requests. Please try again later.');
  });

  it('shows the generic error for a server failure', async () => {
    await openForm();
    await submit('anna', 'secret');
    controller
      .expectOne('/idp/account/login')
      .flush('boom', { status: 500, statusText: 'Server Error' });
    await settle(fixture);

    expect(errorText()).toBe('Something went wrong');
    expect(TestBed.inject(NotificationService).notifications()).toEqual([]);
  });

  it('translates the page to Polish', async () => {
    await openForm();
    (element.querySelectorAll('app-language-switcher button')[1] as HTMLButtonElement).click();
    await settle(fixture);

    expect(element.querySelector('h1')?.textContent).toBe('Zaloguj się');
    expect(element.querySelector('label[for="password"]')?.textContent).toBe('Hasło');
  });
});
