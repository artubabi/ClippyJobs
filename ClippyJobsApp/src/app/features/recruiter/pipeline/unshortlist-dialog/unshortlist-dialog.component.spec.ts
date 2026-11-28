import { TestBed } from '@angular/core/testing';
import { LanguageService } from '../../../../core/i18n/language.service';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { UnshortlistTarget } from '../pipeline.models';
import { UnshortlistDialogComponent } from './unshortlist-dialog.component';

describe('UnshortlistDialogComponent', () => {
  async function render(target: UnshortlistTarget = 'Assessed') {
    await TestBed.configureTestingModule({
      imports: [UnshortlistDialogComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(UnshortlistDialogComponent);
    fixture.componentRef.setInput('referenceNumber', 'K7M2Q9X4VB');
    fixture.componentRef.setInput('target', target);
    const confirmed = vi.fn();
    const cancelled = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const textarea = element.querySelector('textarea')!;
    const submit = () => {
      element.querySelector('form')!.dispatchEvent(new Event('submit'));
      return fixture.whenStable();
    };
    const type = (value: string) => {
      textarea.value = value;
      textarea.dispatchEvent(new Event('input'));
    };
    return { fixture, element, textarea, submit, type, confirmed, cancelled };
  }

  it.each([
    ['Assessed', 'Move K7M2Q9X4VB back to assessed', 'Move back to assessed'],
    ['New', 'Move K7M2Q9X4VB back to new', 'Move back to new'],
  ] as [UnshortlistTarget, string, string][])(
    'is a labelled modal dialog that names the target %s',
    async (target, title, confirm) => {
      const { element } = await render(target);

      expect(element.querySelector('[role="dialog"]')?.getAttribute('aria-modal')).toBe('true');
      expect(element.querySelector('h2')?.textContent?.trim()).toBe(title);
      expect(element.querySelector('label')?.textContent).toBe('Reason (optional)');
      expect(element.querySelector('button[type="submit"]')?.textContent?.trim()).toBe(confirm);
    },
  );

  it('puts the focus in the reason field', async () => {
    const { textarea } = await render();

    expect(document.activeElement).toBe(textarea);
  });

  it.each(['', '   \n'])('confirms without a reason (%j)', async (value) => {
    const { element, type, submit, confirmed } = await render();
    type(value);

    await submit();

    expect(confirmed).toHaveBeenCalledWith(null);
    expect(element.querySelector('.field-error')).toBeNull();
  });

  it('confirms with the trimmed reason', async () => {
    const { type, submit, confirmed } = await render();
    type('  Shortlisted by mistake ');

    await submit();

    expect(confirmed).toHaveBeenCalledWith('Shortlisted by mistake');
  });

  it('refuses a reason that is too long', async () => {
    const { element, type, submit, confirmed } = await render();
    type('x'.repeat(1001));

    await submit();

    expect(confirmed).not.toHaveBeenCalled();
    expect(element.querySelector('.field-error')).not.toBeNull();
  });

  it('cancels with the button, the backdrop and the Escape key', async () => {
    const { element, cancelled } = await render();

    element.querySelector<HTMLButtonElement>('button.secondary')!.click();
    element.querySelector<HTMLElement>('.scrim')!.click();
    element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(cancelled).toHaveBeenCalledTimes(3);
  });

  it('ignores cancel, the backdrop and Escape while a request is running', async () => {
    const { fixture, element, cancelled } = await render();
    fixture.componentRef.setInput('busy', true);
    await fixture.whenStable();

    element.querySelector<HTMLButtonElement>('button.secondary')!.click();
    element.querySelector<HTMLElement>('.scrim')!.click();
    element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(cancelled).not.toHaveBeenCalled();
  });

  it('is translated', async () => {
    const { fixture, element } = await render('New');
    TestBed.inject(LanguageService).use('pl');
    await fixture.whenStable();

    expect(element.querySelector('h2')?.textContent?.trim()).toBe('Cofnij K7M2Q9X4VB do nowych');
    expect(element.querySelector('label')?.textContent).toBe('Powód (opcjonalnie)');
  });
});
