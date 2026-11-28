import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { DashboardApiService } from './dashboard-api.service';
import { emptyDashboard } from './dashboard.testing';

describe('DashboardApiService', () => {
  let service: DashboardApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(DashboardApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('reads the dashboard without an error toast', () => {
    service.get().subscribe();

    const request = controller.expectOne('/api/dashboard');
    expect(request.request.method).toBe('GET');
    expect(request.request.context.get(NOTIFY_ON_ERROR)).toBe(false);
    request.flush(emptyDashboard());
  });

  it('reads the agent status from the dashboard', () => {
    let status: string | undefined;
    service.agentStatus().subscribe((value) => (status = value));

    controller
      .expectOne('/api/dashboard')
      .flush(emptyDashboard({ agent: { status: 'Unreachable' } }));

    expect(status).toBe('Unreachable');
  });
});
