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
});
