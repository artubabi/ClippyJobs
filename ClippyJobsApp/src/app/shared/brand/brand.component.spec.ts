import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../testing/transloco-testing';
import { BrandComponent } from './brand.component';

describe('BrandComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(BrandComponent);
    fixture.componentRef.setInput('link', '/careers');
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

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

  // jsdom cannot measure layout, so the test checks the styles the shared baseline relies on.
  it('lets the name define the baseline and centres the clip on the text instead', async () => {
    const element = await render();

    const link = element.querySelector('a')!;
    // Any inline-level display keeps the text as the baseline; a flex or grid box would not.
    expect(getComputedStyle(link).display).not.toMatch(/flex|grid/);
    expect(link.firstElementChild?.tagName.toLowerCase()).toBe('svg');
    expect(link.lastElementChild?.textContent?.trim()).toBe('ClippyJobs');
    expect(getComputedStyle(element.querySelector('svg')!).verticalAlign).toBe('middle');
  });
});
