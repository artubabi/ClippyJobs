import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { ShortlistDialogComponent, ShortlistDialogMode } from './shortlist-dialog.component';

describe('ShortlistDialogComponent', () => {
  async function render(mode: ShortlistDialogMode, count = 2, modified = false) {
    await TestBed.configureTestingModule({
      imports: [ShortlistDialogComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(ShortlistDialogComponent);
    fixture.componentRef.setInput('mode', mode);
    fixture.componentRef.setInput('count', count);
    fixture.componentRef.setInput('modified', modified);
    const confirmed = vi.fn();
    const cancelled = vi.fn();
    fixture.componentInstance.confirmed.subscribe(confirmed);
    fixture.componentInstance.cancelled.subscribe(cancelled);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const submit = () => {
      element.querySelector('form')!.dispatchEvent(new Event('submit'));
      return fixture.whenStable();
    };
    return { fixture, element, submit, confirmed, cancelled };
  }

  describe('while a request is running', () => {
    it('ignores cancel, the scrim and Escape', async () => {
      const { fixture, element, cancelled } = await render('accept');
      fixture.componentRef.setInput('busy', true);
      await fixture.whenStable();

      element.querySelector<HTMLButtonElement>('button.secondary')!.click();
      element.querySelector<HTMLElement>('.scrim')!.click();
      element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      expect(cancelled).not.toHaveBeenCalled();
    });

    it('cancels again once the request is done', async () => {
      const { element, cancelled } = await render('accept');

      element.querySelector<HTMLElement>('.scrim')!.click();

      expect(cancelled).toHaveBeenCalledOnce();
    });
  });

  describe('accepting', () => {
    it('is a labelled modal dialog that states the count and that nobody is rejected', async () => {
      const { element } = await render('accept', 3);

      expect(element.querySelector('[role="dialog"]')?.getAttribute('aria-modal')).toBe('true');
      expect(element.querySelector('h2')?.textContent).toContain('(3)');
      expect(element.textContent).toContain('Nobody is rejected');
      expect(element.querySelector('textarea')).toBeNull();
    });

    it('says when the selection differs from the proposal', async () => {
      const { element } = await render('accept', 1, true);

      expect(element.textContent).toContain('differs from the proposal');
    });

    it('puts the focus on the confirm button and confirms without a reason', async () => {
      const { element, submit, confirmed } = await render('accept');

      expect(document.activeElement).toBe(element.querySelector('button[type="submit"]'));
      await submit();

      expect(confirmed).toHaveBeenCalledWith('');
    });
  });

  describe('dismissing', () => {
    function type(element: HTMLElement, value: string) {
      const textarea = element.querySelector('textarea')!;
      textarea.value = value;
      textarea.dispatchEvent(new Event('input'));
    }

    it('puts the focus in the reason field', async () => {
      const { element } = await render('dismiss');

      expect(document.activeElement).toBe(element.querySelector('textarea'));
    });

    it.each(['', '  \n '])('requires a reason (%j)', async (value) => {
      const { element, submit, confirmed, fixture } = await render('dismiss');
      type(element, value);

      await submit();
      fixture.detectChanges();

      expect(confirmed).not.toHaveBeenCalled();
      expect(element.querySelector('[role="alert"]')?.textContent).toContain('required');
      expect(element.querySelector('textarea')?.getAttribute('aria-invalid')).toBe('true');
    });

    it('confirms with the trimmed reason', async () => {
      const { element, submit, confirmed } = await render('dismiss');
      type(element, '  Wrong profile.  ');

      await submit();

      expect(confirmed).toHaveBeenCalledWith('Wrong profile.');
    });

    it('does not accept a reason that is too long', async () => {
      const { element, submit, confirmed, fixture } = await render('dismiss');
      const textarea = element.querySelector('textarea')!;
      textarea.removeAttribute('maxlength');
      type(element, 'x'.repeat(1001));

      await submit();
      fixture.detectChanges();

      expect(confirmed).not.toHaveBeenCalled();
      expect(element.querySelector('[role="alert"]')?.textContent).toContain('too long');
    });
  });

  it.each(['accept', 'dismiss'] as const)(
    'cancels with Escape and the cancel button (%s)',
    async (mode) => {
      const { element, cancelled, fixture } = await render(mode);

      element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      element.querySelector<HTMLButtonElement>('button.secondary')!.click();
      fixture.detectChanges();

      expect(cancelled).toHaveBeenCalledTimes(2);
    },
  );
});
