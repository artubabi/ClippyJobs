import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NOTIFY_ON_ERROR } from '../../../core/http/notify-on-error';
import { PipelineApiService } from './pipeline-api.service';

describe('PipelineApiService', () => {
  let api: PipelineApiService;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(PipelineApiService);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('lists the applications of a posting without a toast on failure', () => {
    api.listByPosting('p-1').subscribe();

    const request = controller.expectOne('/api/job-postings/p-1/applications');
    expect(request.request.method).toBe('GET');
    expect(request.request.context.get(NOTIFY_ON_ERROR)).toBe(false);
    request.flush([]);
  });

  it('reads the detail and the original CV as a blob', () => {
    api.get('a-1').subscribe();
    api.cv('a-1').subscribe();

    controller.expectOne('/api/applications/a-1').flush({});
    const cv = controller.expectOne('/api/applications/a-1/cv');
    expect(cv.request.responseType).toBe('blob');
    expect(cv.request.context.get(NOTIFY_ON_ERROR)).toBe(false);
    cv.flush(new Blob());
  });

  it('posts the decisions', () => {
    api.shortlist('a-1').subscribe();
    api.move('a-1', 'Interviewed').subscribe();
    api.reject('a-1', 'Not a fit').subscribe();
    api.unshortlist('a-1', null).subscribe();

    const shortlist = controller.expectOne('/api/applications/a-1/shortlist');
    expect(shortlist.request.method).toBe('POST');
    expect(shortlist.request.context.get(NOTIFY_ON_ERROR)).toBe(true);
    shortlist.flush(null);
    const move = controller.expectOne('/api/applications/a-1/move');
    expect(move.request.body).toEqual({ stage: 'Interviewed' });
    move.flush(null);
    const reject = controller.expectOne('/api/applications/a-1/reject');
    expect(reject.request.body).toEqual({ reason: 'Not a fit' });
    reject.flush(null);
    const unshortlist = controller.expectOne('/api/applications/a-1/unshortlist');
    expect(unshortlist.request.method).toBe('POST');
    expect(unshortlist.request.body).toEqual({ reason: null });
    unshortlist.flush(null);
  });
});
