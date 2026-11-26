import { ComponentFixture, TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../testing/transloco-testing';
import { LanguageSwitcherComponent } from './language-switcher.component';

describe('LanguageSwitcherComponent', () => {
  let fixture: ComponentFixture<LanguageSwitcherComponent>;
  let element: HTMLElement;

  beforeEach(async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [LanguageSwitcherComponent, translocoTesting()],
    }).compileComponents();
    fixture = TestBed.createComponent(LanguageSwitcherComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  function button(label: string) {
    return Array.from(element.querySelectorAll('button')).find(
      (candidate) => candidate.textContent?.trim() === label,
    ) as HTMLButtonElement;
  }

  it('offers English and Polish and marks the active one', () => {
    expect(button('EN').getAttribute('aria-pressed')).toBe('true');
    expect(button('PL').getAttribute('aria-pressed')).toBe('false');
  });

  it('is labelled with the translated group name', () => {
    expect(element.querySelector('[role="group"]')?.getAttribute('aria-label')).toBe('Language');
  });

  it('switches the language, the group label and the html lang attribute on click', async () => {
    button('PL').click();
    await fixture.whenStable();

    expect(button('PL').getAttribute('aria-pressed')).toBe('true');
    expect(element.querySelector('[role="group"]')?.getAttribute('aria-label')).toBe('Język');
    expect(document.documentElement.lang).toBe('pl');
    expect(localStorage.getItem('clippyjobs.language')).toBe('pl');
  });
});
