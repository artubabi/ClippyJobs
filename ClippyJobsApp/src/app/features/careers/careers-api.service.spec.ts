import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { fakeToken, secondsFromNow } from '../../../testing/fake-token';
import { translocoTesting } from '../../../testing/transloco-testing';
import { TOKEN_STORAGE_KEY } from '../../core/auth/auth.service';
import { authInterceptor } from '../../core/auth/auth.interceptor';
import { NOTIFY_ON_ERROR } from '../../core/http/notify-on-error';
import { CareersApiService } from './careers-api.service';

describe('CareersApiService', () => {
  let service: CareersApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    sessionStorage.setItem(
      TOKEN_STORAGE_KEY,
      fakeToken({ exp: secondsFromNow(3600), role: 'Recruiter' }),
    );
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    service = TestBed.inject(CareersApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  it('lists the published postings', () => {
    service.listPostings().subscribe();

    const request = controller.expectOne('/api/public/job-postings');
    expect(request.request.method).toBe('GET');
    request.flush([]);
  });

  it('gets one posting', () => {
    service.getPosting('p-1').subscribe();

    const request = controller.expectOne('/api/public/job-postings/p-1');
    expect(request.request.method).toBe('GET');
    request.flush({});
  });

  it('lists the CVs with the posting id so used CVs are flagged', () => {
    service.listCvs('p-1').subscribe();

    const request = controller.expectOne('/api/public/cvs?jobPostingId=p-1');
    expect(request.request.method).toBe('GET');
    request.flush([]);
  });

  it('applies by posting id and CV name only', () => {
    service.apply('p-1', 'backend-strong-01').subscribe();

    const request = controller.expectOne('/api/public/job-postings/p-1/applications');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ cvName: 'backend-strong-01' });
    request.flush({ referenceNumber: '7K3M9XQ2PD' });
  });

  it('never sends an authorization header to the public endpoints, even when signed in', () => {
    service.listPostings().subscribe();
    service.getPosting('p-1').subscribe();
    service.listCvs('p-1').subscribe();
    service.apply('p-1', 'a').subscribe();

    for (const request of controller.match(() => true)) {
      expect(request.request.headers.has('Authorization')).toBe(false);
      request.flush([]);
    }
  });

  it('does attach the token to other API calls, so the check above is meaningful', () => {
    TestBed.inject(HttpClient).get('/api/job-postings').subscribe();

    const request = controller.expectOne('/api/job-postings');
    expect(request.request.headers.get('Authorization')).toMatch(/^Bearer /);
    request.flush([]);
  });

  it('handles errors itself instead of showing a toast', () => {
    service.listPostings().subscribe({ error: () => undefined });

    const request = controller.expectOne('/api/public/job-postings');
    expect(request.request.context.get(NOTIFY_ON_ERROR)).toBe(false);
    request.flush({}, { status: 500, statusText: 'Error' });
  });
});
