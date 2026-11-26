import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { JobPostingsApiService } from './job-postings-api.service';

describe('JobPostingsApiService', () => {
  let service: JobPostingsApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(JobPostingsApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('lists all postings without a query', () => {
    service.list().subscribe();

    const request = controller.expectOne('/api/job-postings');
    expect(request.request.method).toBe('GET');
    expect(request.request.params.keys()).toEqual([]);
    request.flush([]);
  });

  it('lists postings filtered by status', () => {
    service.list('Published').subscribe();

    const request = controller.expectOne((candidate) => candidate.url === '/api/job-postings');
    expect(request.request.params.get('status')).toBe('Published');
    request.flush([]);
  });

  it('gets a posting', () => {
    service.get('p-1').subscribe();

    expect(controller.expectOne('/api/job-postings/p-1').request.method).toBe('GET');
  });

  it('creates a posting', () => {
    service.create({ title: 'Engineer', description: 'Builds things' }).subscribe();

    const request = controller.expectOne('/api/job-postings');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ title: 'Engineer', description: 'Builds things' });
  });

  it('updates a posting', () => {
    service.update('p-1', { title: 'Engineer', description: 'Builds things' }).subscribe();

    const request = controller.expectOne('/api/job-postings/p-1');
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ title: 'Engineer', description: 'Builds things' });
  });

  it('adds a requirement', () => {
    service.addRequirement('p-1', { description: 'C#', kind: 'Mandatory', weight: 5 }).subscribe();

    const request = controller.expectOne('/api/job-postings/p-1/requirements');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ description: 'C#', kind: 'Mandatory', weight: 5 });
  });

  it('removes a requirement', () => {
    service.removeRequirement('p-1', 'r-1').subscribe();

    expect(controller.expectOne('/api/job-postings/p-1/requirements/r-1').request.method).toBe(
      'DELETE',
    );
  });

  it.each([
    ['publish', '/api/job-postings/p-1/publish'],
    ['close', '/api/job-postings/p-1/close'],
  ] as const)('calls %s with a POST', (action, url) => {
    service[action]('p-1').subscribe();

    expect(controller.expectOne(url).request.method).toBe('POST');
  });
});
