import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ScreeningApiService } from './screening-api.service';

describe('ScreeningApiService', () => {
  let service: ScreeningApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(ScreeningApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('reads the eligible count of a posting', () => {
    service.eligibleCount('p-1').subscribe();

    const request = controller.expectOne('/api/job-postings/p-1/screening-eligible-count');
    expect(request.request.method).toBe('GET');
    request.flush({ count: 3, maxPerRun: 50 });
  });

  it('lists the runs of a posting', () => {
    service.history('p-1').subscribe();

    expect(controller.expectOne('/api/job-postings/p-1/screening-runs').request.method).toBe('GET');
  });

  it('starts a run with the requested count', () => {
    service.start('p-1', 5).subscribe();

    const request = controller.expectOne('/api/job-postings/p-1/screening-runs');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ count: 5 });
  });

  it('reads one run', () => {
    service.run('run-1').subscribe();

    expect(controller.expectOne('/api/screening-runs/run-1').request.method).toBe('GET');
  });
});
