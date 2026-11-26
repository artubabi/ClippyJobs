import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CORRELATION_ID_HEADER, correlationIdInterceptor } from './correlation-id.interceptor';

describe('correlationIdInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([correlationIdInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  });

  it('adds a unique correlation id to API requests', () => {
    http.get('/api/job-postings').subscribe();
    http.get('/api/job-postings').subscribe();

    const [first, second] = controller.match('/api/job-postings');
    const firstId = first.request.headers.get(CORRELATION_ID_HEADER);
    expect(firstId).toMatch(/^[0-9a-f-]{36}$/);
    expect(second.request.headers.get(CORRELATION_ID_HEADER)).not.toBe(firstId);
  });

  it('does not touch requests to other URLs', () => {
    http.get('/i18n/en.json').subscribe();

    expect(controller.expectOne('/i18n/en.json').request.headers.has(CORRELATION_ID_HEADER)).toBe(
      false,
    );
  });
});
