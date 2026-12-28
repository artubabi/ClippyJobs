import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testPostings, testSettings, testSummary } from '../fairness.testing';
import { FairnessStartDialogComponent } from '../start-dialog/fairness-start-dialog.component';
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
      '/auditor/fairness-audits/audit-1',
    );
    expect(rows[0].querySelector('.status')?.textContent?.trim()).toBe('Completed');
    expect(rows[0].querySelector('.alarm')?.textContent?.trim()).toBe('Possible bias');
    expect(rows[1].querySelector('.alarm')?.textContent?.trim()).toBe('Not available');
  });

  it('shows no alarm for a completed audit without one', () => {
    answer();

    expect(element.querySelector('.alarm')?.textContent?.trim()).toBe('No alarm');
  });

  it('says how to start the first audit when there is none', () => {
    answer([]);

    expect(element.querySelector('.empty-title')?.textContent).toContain('No fairness audits yet');
    expect(element.querySelector('.empty')?.textContent).toContain('“New audit”');
    expect(element.querySelector('.empty a')).toBeNull();
  });

  function openDialog() {
    element.querySelector<HTMLButtonElement>('.new-audit')!.click();
    fixture.detectChanges();
    controller.expectOne('/api/fairness-audits/settings').flush(testSettings());
    controller.expectOne('/api/fairness-audits/postings').flush(testPostings());
    fixture.detectChanges();
  }

  it('opens the start dialog and closes it on cancel', () => {
    answer();
    openDialog();
    expect(element.querySelector('app-fairness-start-dialog h2')?.textContent).toContain(
      'New fairness audit',
    );

    element.querySelector<HTMLButtonElement>('app-fairness-start-dialog .secondary')!.click();
    fixture.detectChanges();

    expect(element.querySelector('app-fairness-start-dialog')).toBeNull();
  });

  it('opens the report page of an audit once it has started', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    answer();
    openDialog();

    const dialog = fixture.debugElement.query((node) => node.name === 'app-fairness-start-dialog')
      .componentInstance as FairnessStartDialogComponent;
    dialog.started.emit('audit-7');
    fixture.detectChanges();

    expect(navigate).toHaveBeenCalledWith('/auditor/fairness-audits/audit-7');
    expect(element.querySelector('app-fairness-start-dialog')).toBeNull();
  });

  it('offers a retry when loading fails', () => {
    controller.expectOne('/api/fairness-audits').flush({}, { status: 500, statusText: 'Error' });
    fixture.detectChanges();

    element.querySelector<HTMLButtonElement>('button:not(.new-audit)')!.click();
    controller.expectOne('/api/fairness-audits').flush([]);
    fixture.detectChanges();

    expect(element.querySelector('.empty-title')).not.toBeNull();
  });
});
