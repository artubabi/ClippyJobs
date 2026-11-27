import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { CvFlagsComponent } from './cv-flags.component';

describe('CvFlagsComponent', () => {
  async function render(flags: string[], explain = false) {
    await TestBed.configureTestingModule({
      imports: [CvFlagsComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(CvFlagsComponent);
    fixture.componentRef.setInput('flags', flags);
    fixture.componentRef.setInput('explain', explain);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('renders nothing for a clean CV', async () => {
    const element = await render([]);

    expect(element.querySelector('.flags')).toBeNull();
  });

  it('shows a warning badge for each flag', async () => {
    const element = await render(['HiddenText', 'InstructionPattern']);

    const labels = Array.from(element.querySelectorAll('.flag .label')).map((label) =>
      label.textContent?.trim(),
    );
    expect(labels).toEqual(['Hidden text detected', 'Instruction-like text removed']);
    expect(element.querySelector('.explanation')).toBeNull();
    expect(element.querySelector('.flag')?.getAttribute('title')).toContain('white or microscopic');
  });

  it('explains the flags when asked to', async () => {
    const element = await render(['HiddenText'], true);

    expect(element.querySelector('.explanation')?.textContent).toContain('cannot see');
  });
});
