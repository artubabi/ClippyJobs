import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../testing/transloco-testing';
import { PlaceholderPageComponent } from './placeholder-page.component';

describe('PlaceholderPageComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [PlaceholderPageComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(PlaceholderPageComponent);
    fixture.componentRef.setInput('titleKey', 'recruiter.nav.fairnessAudits');
    fixture.componentRef.setInput('descriptionKey', 'placeholders.fairnessAudits');
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('shows the translated title, description and status', async () => {
    const { element } = await render();

    expect(element.querySelector('h1')?.textContent).toBe('Fairness audits');
    expect(element.querySelector('.description')?.textContent).toBe(
      'Check whether screening treats candidates equally.',
    );
    expect(element.querySelector('.status')?.textContent).toBe('Coming soon.');
  });
});
