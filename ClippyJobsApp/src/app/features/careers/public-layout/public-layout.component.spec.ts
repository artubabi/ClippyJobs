import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { PublicLayoutComponent } from './public-layout.component';

describe('PublicLayoutComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [PublicLayoutComponent, translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(PublicLayoutComponent);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('renders the header, the open positions link, the language switcher and the main landmark', async () => {
    const { element } = await render();

    expect(element.querySelector('header')?.textContent).toContain('ClippyJobs');
    expect(element.querySelector('nav')?.textContent).toContain('Open positions');
    expect(element.querySelector('app-language-switcher')).not.toBeNull();
    expect(element.querySelector('main')).not.toBeNull();
  });

  it('translates its texts when the language changes', async () => {
    const { fixture, element } = await render();

    (element.querySelectorAll('app-language-switcher button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(element.querySelector('nav')?.textContent).toContain('Otwarte stanowiska');
  });

  // jsdom cannot measure layout, so the test checks the structure and styles the shared baseline relies on.
  it('aligns the brand and the open positions link on one text baseline and centres the language switcher', async () => {
    const { element } = await render();

    const header = element.querySelector('header')!;
    expect(getComputedStyle(header).alignItems).toBe('baseline');
    expect(getComputedStyle(header).flexWrap).toBe('wrap');
    expect(Array.from(header.children).map((child) => child.tagName.toLowerCase())).toEqual([
      'app-brand',
      'nav',
      'app-language-switcher',
    ]);
    // The nav takes part in the baseline group: its own alignment, or the row's when it has none.
    const navAlignSelf = getComputedStyle(header.querySelector('nav')!).alignSelf;
    const navAlignment = ['', 'auto', 'normal'].includes(navAlignSelf)
      ? getComputedStyle(header).alignItems
      : navAlignSelf;
    expect(navAlignment).toBe('baseline');
    expect(getComputedStyle(header.querySelector('app-language-switcher')!).alignSelf).toBe(
      'center',
    );
  });
});
