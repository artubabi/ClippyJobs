import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { AgentStatusApiService } from './agent-status-api.service';

describe('AgentStatusApiService', () => {
  let service: AgentStatusApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(AgentStatusApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('reads the agent status from its own endpoint without an error toast', () => {
    let status: string | undefined;
    service.get().subscribe((value) => (status = value));

    const request = controller.expectOne('/api/agent-status');
    expect(request.request.method).toBe('GET');
    expect(request.request.context.get(NOTIFY_ON_ERROR)).toBe(false);
    request.flush({ status: 'Unreachable' });

    expect(status).toBe('Unreachable');
  });
});
