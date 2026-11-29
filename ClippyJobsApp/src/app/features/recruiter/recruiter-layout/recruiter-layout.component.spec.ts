import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthService } from '../../../core/auth/auth.service';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { RecruiterLayoutComponent } from './recruiter-layout.component';

describe('RecruiterLayoutComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [RecruiterLayoutComponent, translocoTesting()],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    }).compileComponents();
    const fixture = TestBed.createComponent(RecruiterLayoutComponent);
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('renders the side navigation with all recruiter areas', async () => {
    const { element } = await render();

    const links = Array.from(element.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(links).toEqual([
      'Dashboard',
      'Job postings',
      'Pipeline',
      'Screening',
      'Fairness audits',
    ]);
  });

  it('gives pages that ask for it the full width', async () => {
    await TestBed.configureTestingModule({
      imports: [RecruiterLayoutComponent, translocoTesting()],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          {
            path: '',
            component: RecruiterLayoutComponent,
            children: [
              { path: 'board', data: { wide: true }, children: [] },
              { path: 'other', children: [] },
            ],
          },
        ]),
      ],
    }).compileComponents();
    const harness = await RouterTestingHarness.create();

    await harness.navigateByUrl('/board');
    expect(harness.routeNativeElement?.querySelector('main')?.classList).toContain('wide');

    await harness.navigateByUrl('/other');
    expect(harness.routeNativeElement?.querySelector('main')?.classList).not.toContain('wide');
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
    expect(links).toEqual([
      'Pulpit',
      'Ogłoszenia',
      'Proces rekrutacji',
      'Selekcja',
      'Audyty uczciwości',
    ]);
  });

  it('signs the recruiter out with the translated sign out button', async () => {
    const { fixture, element } = await render();
    const logout = vi.spyOn(TestBed.inject(AuthService), 'logout');
    const button = element.querySelector<HTMLButtonElement>('.sign-out')!;
    expect(button.textContent?.trim()).toBe('Sign out');

    button.click();
    await fixture.whenStable();

    expect(logout).toHaveBeenCalledOnce();
  });

  it('translates the sign out button', async () => {
    const { fixture, element } = await render();

    (element.querySelectorAll('app-language-switcher button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(element.querySelector('.sign-out')?.textContent?.trim()).toBe('Wyloguj się');
  });

  it('opens and closes the assistant panel from the header and returns the focus to the button', async () => {
    const { fixture, element } = await render();
    const button = element.querySelector<HTMLButtonElement>('.assistant-toggle')!;
    expect(button.textContent?.trim()).toBe('Assistant');
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(element.querySelector('app-assistant-panel')).toBeNull();

    button.click();
    await fixture.whenStable();

    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(button.getAttribute('aria-controls')).toBe('assistant-panel');
    expect(element.querySelector('#assistant-panel')).not.toBeNull();

    element.querySelector<HTMLButtonElement>('app-assistant-panel .close')!.click();
    await fixture.whenStable();

    expect(element.querySelector('app-assistant-panel')).toBeNull();
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(button);
  });

  // jsdom cannot measure layout, so the test checks the structure and styles the shared baseline relies on.
  it('aligns the brand and the title on one text baseline and centres the controls', async () => {
    const { element } = await render();

    const header = element.querySelector('header')!;
    expect(getComputedStyle(header).alignItems).toBe('baseline');
    expect(header.children[0].tagName.toLowerCase()).toBe('app-brand');
    expect(header.children[1].classList).toContain('title');
    expect(header.children[2].classList).toContain('actions');
    expect(header.children).toHaveLength(3);

    const actions = header.querySelector(':scope > .actions')!;
    expect(getComputedStyle(actions).alignSelf).toBe('center');
    expect(actions.querySelector('.assistant-toggle')).not.toBeNull();
    expect(actions.querySelector('app-language-switcher')).not.toBeNull();
    expect(actions.querySelector('.sign-out')).not.toBeNull();
  });
});
