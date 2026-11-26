import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../testing/transloco-testing';
import { BrandComponent } from './brand.component';

describe('BrandComponent', () => {
  it('shows the app name as a link to the given route and hides the decorative clip from assistive technology', async () => {
    await TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(BrandComponent);
    fixture.componentRef.setInput('link', '/careers');
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    const link = element.querySelector('a');
    expect(link?.textContent?.trim()).toBe('ClippyJobs');
    expect(link?.getAttribute('href')).toBe('/careers');
    expect(element.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
  });
});
