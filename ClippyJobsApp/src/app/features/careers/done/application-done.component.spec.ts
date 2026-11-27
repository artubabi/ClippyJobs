import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { ApplicationDoneComponent } from './application-done.component';

@Component({ template: 'the posting' })
class PostingStubComponent {}

describe('ApplicationDoneComponent', () => {
  let harness: RouterTestingHarness;
  let router: Router;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [
        provideRouter(
          [
            { path: 'careers/:id', component: PostingStubComponent },
            { path: 'careers/:id/apply/done', component: ApplicationDoneComponent },
          ],
          withComponentInputBinding(),
        ),
      ],
    });
    harness = await RouterTestingHarness.create();
    router = TestBed.inject(Router);
  });

  async function open(state?: object) {
    await router.navigateByUrl('/careers/p-1/apply/done', { state });
    await harness.fixture.whenStable();
  }

  function text(selector: string) {
    return (harness.routeNativeElement as HTMLElement).querySelector(selector)?.textContent?.trim();
  }

  it('shows the reference number and the posting it belongs to', async () => {
    await open({ referenceNumber: '7K3M9XQ2PD', postingTitle: 'Data Analyst' });

    expect(text('h1')).toBe('Application sent');
    expect(text('.lead')).toBe('Your application for Data Analyst has been received.');
    expect(text('.reference')).toBe('7K3M9XQ2PD');
    expect(text('.label')).toBe('Reference number');
    expect(text('.note')).toContain('Quote this number');
  });

  it('moves the focus to the heading so screen readers announce the confirmation', async () => {
    await open({ referenceNumber: '7K3M9XQ2PD' });

    expect(document.activeElement).toBe(
      (harness.routeNativeElement as HTMLElement).querySelector('h1'),
    );
  });

  it('works without a posting title', async () => {
    await open({ referenceNumber: '7K3M9XQ2PD' });

    expect(text('.lead')).toBe('Your application has been received.');
  });

  it('links back to the open positions', async () => {
    await open({ referenceNumber: '7K3M9XQ2PD' });

    expect(
      (harness.routeNativeElement as HTMLElement).querySelector('a.button')?.getAttribute('href'),
    ).toBe('/careers');
  });

  it('stays on the page and does not redirect when the reference number is there', async () => {
    await open({ referenceNumber: '7K3M9XQ2PD' });

    expect(router.url).toBe('/careers/p-1/apply/done');
  });

  it('sends a visitor without a reference number back to the posting', async () => {
    await open();

    expect(router.url).toBe('/careers/p-1');
    expect((harness.routeNativeElement as HTMLElement).textContent).toBe('the posting');
  });
});
