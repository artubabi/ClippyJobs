import { HttpClient, HttpContext, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../testing/transloco-testing';
import { NotificationService } from '../notifications/notification.service';
import { ApiError } from './api-error';
import { CORRELATION_ID_HEADER, correlationIdInterceptor } from './correlation-id.interceptor';
import { NOTIFY_ON_ERROR } from './notify-on-error';
import { errorInterceptor } from './error.interceptor';

describe('errorInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let notifications: NotificationService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([correlationIdInterceptor, errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    notifications = TestBed.inject(NotificationService);
  });

  function failWith(url: string, status: number, body: object | string) {
    let caught: unknown;
    http.get(url).subscribe({ error: (error: unknown) => (caught = error) });
    controller.expectOne(url).flush(body, { status, statusText: 'Error' });
    return caught as ApiError;
  }

  it('shows the translated message of a known error code without a reference', () => {
    failWith('/api/x', 429, { code: 'rate_limit.exceeded', correlationId: 'c-1' });

    expect(notifications.notifications()).toEqual([
      { id: expect.any(Number), message: 'Too many requests. Please try again later.' },
    ]);
  });

  it('uses the active language', () => {
    TestBed.inject(TranslocoService).setActiveLang('pl');

    failWith('/api/x', 403, { code: 'auth.forbidden' });

    expect(notifications.notifications()[0].message).toBe('Nie masz uprawnień do tej operacji');
  });

  it('shows the generic message with the correlation id for an unknown code', () => {
    failWith('/api/x', 422, { code: 'job_posting.unknown_code', correlationId: 'c-2' });

    expect(notifications.notifications()[0]).toMatchObject({
      message: 'Something went wrong',
      correlationId: 'c-2',
    });
  });

  it('shows the generic message with the correlation id for a 500', () => {
    failWith('/api/x', 500, { code: 'unexpected_error', correlationId: 'c-3' });

    expect(notifications.notifications()[0]).toMatchObject({
      message: 'Something went wrong',
      correlationId: 'c-3',
    });
  });

  it('shows the generic message for a 500 without a problem body, using the request correlation id', () => {
    failWith('/api/x', 500, 'Internal Server Error');

    const [notification] = notifications.notifications();
    expect(notification.message).toBe('Something went wrong');
    expect(notification.correlationId).toMatch(/^[0-9a-f-]{36}$/);
  });

  it('shows the generic message with the request correlation id for a network error', () => {
    let caught: unknown;
    http.get('/api/x').subscribe({ error: (error: unknown) => (caught = error) });
    const request = controller.expectOne('/api/x');

    request.error(new ProgressEvent('error'), { status: 0 });

    const [notification] = notifications.notifications();
    expect(notification.message).toBe('Something went wrong');
    expect(notification.correlationId).toBe(request.request.headers.get(CORRELATION_ID_HEADER));
    expect((caught as ApiError).status).toBe(0);
  });

  it('exposes field errors on the rethrown ApiError', () => {
    const error = failWith('/api/x', 400, {
      code: 'validation_failed',
      correlationId: 'c-4',
      errors: { title: ['required'] },
    });

    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(400);
    expect(error.code).toBe('validation_failed');
    expect(error.correlationId).toBe('c-4');
    expect(error.fieldErrors).toEqual({ title: ['required'] });
  });

  it('exposes the wait of a 429 from Retry-After and ignores a missing or invalid value', () => {
    let caught: ApiError | undefined;
    http.get('/api/x').subscribe({ error: (error: ApiError) => (caught = error) });
    controller
      .expectOne('/api/x')
      .flush(
        { code: 'rate_limit.exceeded' },
        { status: 429, statusText: 'Error', headers: { 'Retry-After': '93' } },
      );

    expect(caught?.retryAfterSeconds).toBe(93);
    expect(failWith('/api/y', 429, { code: 'rate_limit.exceeded' }).retryAfterSeconds).toBe(
      undefined,
    );
  });

  it('rethrows the ApiError without a notification when the request opts out', () => {
    let caught: unknown;
    http
      .get('/api/x', { context: new HttpContext().set(NOTIFY_ON_ERROR, false) })
      .subscribe({ error: (error: unknown) => (caught = error) });

    controller
      .expectOne('/api/x')
      .flush({ code: 'auth.forbidden' }, { status: 403, statusText: 'Error' });

    expect(caught).toBeInstanceOf(ApiError);
    expect(notifications.notifications()).toEqual([]);
  });

  it('ignores requests to other URLs', () => {
    failWith('/i18n/en.json', 404, {});

    expect(notifications.notifications()).toEqual([]);
  });
});
