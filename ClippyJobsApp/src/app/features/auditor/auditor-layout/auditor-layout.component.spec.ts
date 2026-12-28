import { provideHttpClient } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { translocoTesting } from '../../../../testing/transloco-testing';
import { AuditorLayoutComponent } from './auditor-layout.component';

describe('AuditorLayoutComponent', () => {
  let fixture: ComponentFixture<AuditorLayoutComponent>;
  let element: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AuditorLayoutComponent, translocoTesting()],
      providers: [provideHttpClient(), provideRouter([])],
    }).compileComponents();
    fixture = TestBed.createComponent(AuditorLayoutComponent);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  it('names the area and links the brand to its start page', () => {
    expect(element.querySelector('.title')?.textContent).toBe('Auditor panel');
    expect(element.querySelector('app-brand a')?.getAttribute('href')).toBe('/auditor');
  });

  it('has the language switcher but neither the recruiter navigation nor the assistant', () => {
    expect(element.querySelector('app-language-switcher')).not.toBeNull();
    expect(element.querySelector('nav')).toBeNull();
    expect(element.querySelector('app-assistant-panel, .assistant-toggle')).toBeNull();
  });

  it('signs out', () => {
    const logout = vi.spyOn(TestBed.inject(AuthService), 'logout');

    element.querySelector<HTMLButtonElement>('.sign-out')!.click();

    expect(logout).toHaveBeenCalled();
  });
});
