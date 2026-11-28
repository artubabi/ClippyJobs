import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testAssessment } from '../screening.testing';
import { AssessmentCardComponent } from './assessment-card.component';

describe('AssessmentCardComponent', () => {
  let fixture: ComponentFixture<AssessmentCardComponent>;
  let element: HTMLElement;

  async function show(overrides = {}, embedded = false) {
    await TestBed.configureTestingModule({
      imports: [AssessmentCardComponent, translocoTesting()],
    }).compileComponents();
    fixture = TestBed.createComponent(AssessmentCardComponent);
    fixture.componentRef.setInput('assessment', testAssessment(overrides));
    fixture.componentRef.setInput('embedded', embedded);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  it('shows the score, recommendation and rationale', async () => {
    await show();

    expect(element.querySelector('.score-value')?.textContent).toBe('86');
    expect(element.querySelector('.recommendation')?.textContent?.trim()).toBe(
      'Recommend shortlisting',
    );
    expect(element.querySelector('.rationale p')?.textContent).toContain('strong delivery record');
  });

  it('shows an evidence row per requirement with level and quote', async () => {
    await show();

    const cells = Array.from(
      element.querySelectorAll('tbody tr:first-child th, tbody tr:first-child td'),
    );
    expect(cells[0].textContent).toContain('Five years of C#');
    expect(cells[0].textContent).toContain('Mandatory');
    expect(cells[1].textContent?.trim()).toBe('Met');
    expect(cells[2].textContent).toBe('Five years of C# and .NET in production');
  });

  it('warns about CV flags and a required human review', async () => {
    await show({ flags: ['HiddenText'], requiresHumanReview: true });

    expect(element.querySelector('app-cv-flags .flag')?.textContent).toContain(
      'Hidden text detected',
    );
    expect(element.querySelector('.review')?.textContent).toContain('human review');
  });

  it('shows no warnings for a clean CV', async () => {
    await show();

    expect(element.querySelector('.review')).toBeNull();
    expect(element.querySelector('app-cv-flags .flag')).toBeNull();
  });

  it('renders agent text as plain text, never as markup', async () => {
    await show({ rationale: '<img src=x onerror=alert(1)><b>bold</b>' });

    expect(element.querySelector('.rationale img')).toBeNull();
    expect(element.querySelector('.rationale b')).toBeNull();
    expect(element.querySelector('.rationale p')?.textContent).toBe(
      '<img src=x onerror=alert(1)><b>bold</b>',
    );
  });

  it('names the application unless it is embedded in a view that already does', async () => {
    await show();
    expect(element.querySelector('.reference')?.textContent).toBe('K7M2Q9X4VB');
    expect(element.classList).not.toContain('embedded');

    fixture.componentRef.setInput('embedded', true);
    await fixture.whenStable();

    expect(element.querySelector('.reference')).toBeNull();
    expect(element.classList).toContain('embedded');
  });

  it('lists the CV flags only when it is not embedded, as the embedding view explains them', async () => {
    await show({ flags: ['HiddenText'], requiresHumanReview: true });
    expect(element.querySelector('app-cv-flags .flag')?.textContent).toContain(
      'Hidden text detected',
    );

    fixture.componentRef.setInput('embedded', true);
    await fixture.whenStable();

    expect(element.querySelector('app-cv-flags')).toBeNull();
    expect(element.querySelector('.review')?.textContent).toContain('human review');
  });

  it('shows the links its host projects below the assessment', async () => {
    @Component({
      imports: [AssessmentCardComponent],
      template: `<app-assessment-card [assessment]="assessment"
        ><a class="link" href="/x">Link</a></app-assessment-card
      >`,
    })
    class HostComponent {
      readonly assessment = testAssessment();
    }
    await TestBed.configureTestingModule({
      imports: [HostComponent, translocoTesting()],
    }).compileComponents();
    const host = TestBed.createComponent(HostComponent);
    await host.whenStable();

    const article = (host.nativeElement as HTMLElement).querySelector('article.assessment')!;
    expect(article.lastElementChild?.matches('a.link')).toBe(true);
  });
});
