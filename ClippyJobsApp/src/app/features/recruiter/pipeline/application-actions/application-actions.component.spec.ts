import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { PipelineStage } from '../pipeline.models';
import { ApplicationActionsComponent } from './application-actions.component';

describe('ApplicationActionsComponent', () => {
  async function render(stage: PipelineStage, busy = false) {
    await TestBed.configureTestingModule({
      imports: [ApplicationActionsComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(ApplicationActionsComponent);
    fixture.componentRef.setInput('stage', stage);
    fixture.componentRef.setInput('busy', busy);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const labels = () =>
      Array.from(element.querySelectorAll('button')).map((button) => button.textContent?.trim());
    return { fixture, element, labels };
  }

  it.each([
    ['New', ['Shortlist', 'Reject']],
    ['Assessed', ['Shortlist', 'Reject']],
    ['Shortlisted', ['Mark as interviewed', 'Reject']],
    ['Interviewed', ['Make an offer', 'Reject']],
    ['Offer', []],
    ['Rejected', []],
  ] as [PipelineStage, string[]][])(
    'offers the right actions in stage %s',
    async (stage, expected) => {
      const { labels } = await render(stage);

      expect(labels()).toEqual(expected);
    },
  );

  it('emits the chosen action', async () => {
    const { fixture, element } = await render('Shortlisted');
    const moved: string[] = [];
    const rejected = vi.fn();
    fixture.componentInstance.move.subscribe((stage) => moved.push(stage));
    fixture.componentInstance.reject.subscribe(rejected);

    const buttons = element.querySelectorAll('button');
    buttons[0].click();
    buttons[1].click();

    expect(moved).toEqual(['Interviewed']);
    expect(rejected).toHaveBeenCalledOnce();
  });

  it('disables the actions while a decision is being saved', async () => {
    const { element } = await render('New', true);

    expect(Array.from(element.querySelectorAll('button')).every((button) => button.disabled)).toBe(
      true,
    );
  });
});
