import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../testing/transloco-testing';
import { NotFoundComponent } from './not-found.component';

describe('NotFoundComponent', () => {
  it('shows the translated message and a link back to the careers area', async () => {
    await TestBed.configureTestingModule({
      imports: [NotFoundComponent, translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(NotFoundComponent);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent).toBe('Page not found');
    expect(element.querySelector('a')?.getAttribute('href')).toBe('/careers');
  });
});
