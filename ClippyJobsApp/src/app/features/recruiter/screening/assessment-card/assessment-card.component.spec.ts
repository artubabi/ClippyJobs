import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testAssessment } from '../screening.testing';
import { AssessmentCardComponent } from './assessment-card.component';

describe('AssessmentCardComponent', () => {
  let fixture: ComponentFixture<AssessmentCardComponent>;
  let element: HTMLElement;

  async function show(overrides = {}) {
    await TestBed.configureTestingModule({
      imports: [AssessmentCardComponent, translocoTesting()],
      providers: [provideRouter([])],
    }).compileComponents();
    fixture = TestBed.createComponent(AssessmentCardComponent);
    fixture.componentRef.setInput('assessment', testAssessment(overrides));
    fixture.componentRef.setInput('postingId', 'p-1');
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

  it('links to the application in the pipeline', async () => {
    await show();

    const link = element.querySelector<HTMLAnchorElement>('a.open')!;
    expect(link.getAttribute('href')).toBe('/recruiter/pipeline?posting=p-1&application=a-1');
    expect(link.textContent).toContain('K7M2Q9X4VB');
  });
});
