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

  const request = {
    attributes: ['Gender' as const],
    pairs: 6,
    repetitions: 2,
    controlPairs: 2,
    seed: null,
    budgetUsd: 5,
  };

  it('reads the settings of the start dialog', () => {
    service.settings().subscribe();

    expect(controller.expectOne('/api/fairness-audits/settings').request.method).toBe('GET');
  });

  it('reads the postings an audit can be started for', () => {
    service.postings().subscribe();

    expect(controller.expectOne('/api/fairness-audits/postings').request.method).toBe('GET');
  });

  it('estimates an audit with the options of the dialog', () => {
    service.estimate(request).subscribe();

    const call = controller.expectOne('/api/fairness-audits/estimate');
    expect(call.request.method).toBe('POST');
    expect(call.request.body).toEqual(request);
  });

  it('starts an audit for a posting', () => {
    service.start('p-1', request).subscribe();

    const call = controller.expectOne('/api/job-postings/p-1/fairness-audits');
    expect(call.request.method).toBe('POST');
    expect(call.request.body).toEqual(request);
  });

  it('cancels an audit', () => {
    service.cancel('audit-1').subscribe();

    expect(controller.expectOne('/api/fairness-audits/audit-1/cancel').request.method).toBe('POST');
  });
});
