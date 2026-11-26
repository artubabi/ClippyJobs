import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { RecruiterLayoutComponent } from './recruiter-layout.component';

describe('RecruiterLayoutComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [RecruiterLayoutComponent, translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(RecruiterLayoutComponent);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('renders the side navigation with all recruiter areas', async () => {
    const { element } = await render();

    const links = Array.from(element.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(links).toEqual(['Job postings', 'Pipeline', 'Screening', 'Fairness audits']);
  });

  it('renders the language switcher and the main landmark', async () => {
    const { element } = await render();

    expect(element.querySelector('app-language-switcher')).not.toBeNull();
    expect(element.querySelector('main')).not.toBeNull();
  });

  it('translates the navigation when the language changes', async () => {
    const { fixture, element } = await render();

    (element.querySelectorAll('app-language-switcher button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();

    const links = Array.from(element.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(links).toEqual(['Ogłoszenia', 'Proces rekrutacji', 'Selekcja', 'Audyty uczciwości']);
  });
});
