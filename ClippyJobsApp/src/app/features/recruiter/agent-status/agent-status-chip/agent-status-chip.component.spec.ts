import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { AgentStatus } from '../agent-status.models';
import { AgentStatusChipComponent } from './agent-status-chip.component';

describe('AgentStatusChipComponent', () => {
  async function render(status: AgentStatus, explain = true) {
    await TestBed.configureTestingModule({
      imports: [AgentStatusChipComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(AgentStatusChipComponent);
    fixture.componentRef.setInput('status', status);
    fixture.componentRef.setInput('explain', explain);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it.each([
    ['Ready' as const, 'Agent ready', 'status-ready'],
    ['NotConfigured' as const, 'Agent not configured', 'status-notconfigured'],
    ['Unreachable' as const, 'Agent unreachable', 'status-unreachable'],
  ])('names the status %s in words', async (status, label, cssClass) => {
    const element = await render(status);

    const chip = element.querySelector('.chip')!;
    expect(chip.textContent?.trim()).toBe(label);
    expect(chip.classList).toContain(cssClass);
    expect(element.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
    expect(element.querySelector('.explanation')?.textContent?.trim()).not.toBe('');
  });

  it('leaves out the explanation when asked to', async () => {
    const element = await render('Ready', false);

    expect(element.querySelector('.explanation')).toBeNull();
  });
});
