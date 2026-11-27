import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FairnessApiService } from './fairness-api.service';

describe('FairnessApiService', () => {
  let service: FairnessApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(FairnessApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('lists the audits', () => {
    service.list().subscribe();

    expect(controller.expectOne('/api/fairness-audits').request.method).toBe('GET');
  });

  it('reads one audit', () => {
    service.get('audit-1').subscribe();

    expect(controller.expectOne('/api/fairness-audits/audit-1').request.method).toBe('GET');
  });
});
