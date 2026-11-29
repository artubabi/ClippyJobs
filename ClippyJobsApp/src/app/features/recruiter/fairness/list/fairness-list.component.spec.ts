import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testSummary } from '../fairness.testing';
import { FairnessListComponent } from './fairness-list.component';

describe('FairnessListComponent', () => {
  let fixture: ComponentFixture<FairnessListComponent>;
  let element: HTMLElement;
  let controller: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [FairnessListComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    controller = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(FairnessListComponent);
    element = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => controller.verify());

  function answer(body = [testSummary()]) {
    controller.expectOne('/api/fairness-audits').flush(body);
    fixture.detectChanges();
  }

  it('lists the audits with posting, status and alarm indicator', () => {
    answer([
      testSummary({ hasAlarm: true }),
      testSummary({ id: 'audit-2', postingTitle: 'Frontend developer', status: 'Running' }),
    ]);

    const rows = element.querySelectorAll('tbody tr');
    expect(rows).toHaveLength(2);
    expect(rows[0].querySelector('a')?.textContent).toBe('Backend developer');
    expect(rows[0].querySelector('a')?.getAttribute('href')).toBe(
      '/recruiter/fairness-audits/audit-1',
    );
    expect(rows[0].querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(rows[0].querySelector('.alarm')?.textContent?.trim()).toBe('Possible bias');
    expect(rows[1].querySelector('.alarm')?.textContent?.trim()).toBe('Not available');
  });

  it('shows no alarm for a completed audit without one', () => {
    answer();

    expect(element.querySelector('.alarm')?.textContent?.trim()).toBe('No alarm');
  });

  it('points to the job postings list to start an audit when there is none', () => {
    answer([]);

    expect(element.querySelector('.empty-title')?.textContent).toContain('No fairness audits yet');
    expect(element.querySelector('.empty')?.textContent).toContain('“Fairness audit”');
    expect(element.querySelector('.empty a')?.getAttribute('href')).toBe('/recruiter/job-postings');
    expect(element.querySelector('code')).toBeNull();
  });

  it('says where audits are started above the list', () => {
    answer();

    expect(element.querySelector('.where')?.textContent).toContain('To start an audit');
    expect(element.querySelector('.where a')?.getAttribute('href')).toBe('/recruiter/job-postings');
  });

  it('offers a retry when loading fails', () => {
    controller.expectOne('/api/fairness-audits').flush({}, { status: 500, statusText: 'Error' });
    fixture.detectChanges();

    (element.querySelector('button') as HTMLButtonElement).click();
    controller.expectOne('/api/fairness-audits').flush([]);
    fixture.detectChanges();

    expect(element.querySelector('.empty-title')).not.toBeNull();
  });
});
