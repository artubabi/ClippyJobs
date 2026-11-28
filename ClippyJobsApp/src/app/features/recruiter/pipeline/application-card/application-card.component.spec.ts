import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { testItem } from '../pipeline.testing';
import { ApplicationCardComponent } from './application-card.component';

describe('ApplicationCardComponent', () => {
  async function render(overrides = {}) {
    await TestBed.configureTestingModule({
      imports: [ApplicationCardComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(ApplicationCardComponent);
    fixture.componentRef.setInput('item', testItem(overrides));
    await fixture.whenStable();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('shows the reference number, CV name and submission date', async () => {
    const { element } = await render();

    expect(element.querySelector('.reference')?.textContent).toBe('K7M2Q9X4VB');
    expect(element.querySelector('.cv')?.textContent).toContain('backend-strong-01');
    expect(element.querySelector('.submitted')?.textContent).toBe('Nov 20, 2026');
  });

  it('marks a flagged CV with a warning badge', async () => {
    const { element } = await render({ flags: ['HiddenText'] });

    expect(element.querySelector('.card')?.classList).toContain('flagged');
    expect(element.querySelector('.flag')?.textContent).toContain('Hidden text detected');
  });

  it('shows no badge for a clean CV', async () => {
    const { element } = await render();

    expect(element.querySelector('.flag')).toBeNull();
    expect(element.querySelector('.card')?.classList).not.toContain('flagged');
  });

  it('shows the latest assessment as score, recommendation and review badge', async () => {
    const { element } = await render({
      latestAssessment: {
        screeningRunId: 'run-1',
        score: 86,
        recommendation: 'Shortlist',
        requiresHumanReview: true,
      },
    });

    expect(element.querySelector('.score')?.textContent).toBe('86');
    expect(element.querySelector('.recommendation')?.textContent?.trim()).toBe(
      'Recommend shortlisting',
    );
    expect(element.querySelector('.review')?.textContent).toContain('Needs human review');
    expect(element.querySelector('.assessment')?.hasAttribute('aria-label')).toBe(false);
    expect(element.querySelector('.assessment .visually-hidden')?.textContent?.trim()).toBe(
      'Latest assessment: score 86, Recommend shortlisting',
    );
    expect(element.querySelector('.score')?.getAttribute('aria-hidden')).toBe('true');
    expect(element.querySelector('.recommendation')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('shows no assessment before the CV was screened', async () => {
    const { element } = await render();

    expect(element.querySelector('.assessment')).toBeNull();
  });

  it('marks an application the agent has assessed', async () => {
    const { element } = await render({ stage: 'Shortlisted', hasAssessment: true });

    expect(element.querySelector('.assessed')?.textContent?.trim()).toBe('Assessed by agent');
  });

  it('shows no agent badge without an assessment', async () => {
    const { element } = await render({ stage: 'Shortlisted' });

    expect(element.querySelector('.assessed')).toBeNull();
  });

  it('opens the detail from the CV name', async () => {
    const { fixture, element } = await render();
    const opened = vi.fn();
    fixture.componentInstance.open.subscribe(opened);

    element.querySelector<HTMLButtonElement>('.cv')!.click();

    expect(opened).toHaveBeenCalledOnce();
  });
});
