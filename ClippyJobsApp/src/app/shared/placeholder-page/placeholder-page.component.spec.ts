import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../testing/transloco-testing';
import { PlaceholderPageComponent } from './placeholder-page.component';

describe('PlaceholderPageComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [PlaceholderPageComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(PlaceholderPageComponent);
    fixture.componentRef.setInput('titleKey', 'recruiter.nav.screening');
    fixture.componentRef.setInput('descriptionKey', 'placeholders.screening');
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('shows the translated title, description and status', async () => {
    const { element } = await render();

    expect(element.querySelector('h1')?.textContent).toBe('Screening');
    expect(element.querySelector('.description')?.textContent).toBe(
      'Let the assistant assess CVs, then review its shortlist.',
    );
    expect(element.querySelector('.status')?.textContent).toBe('Coming soon.');
  });
});
