import { TestBed } from '@angular/core/testing';
import { translocoTesting } from '../../../../../testing/transloco-testing';
import { RejectDialogComponent } from './reject-dialog.component';

describe('RejectDialogComponent', () => {
  async function render() {
    await TestBed.configureTestingModule({
      imports: [RejectDialogComponent, translocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(RejectDialogComponent);
    fixture.componentRef.setInput('referenceNumber', 'K7M2Q9X4VB');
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

  it('is a labelled modal dialog that names the application', async () => {
    const { element } = await render();

    const dialog = element.querySelector('[role="dialog"]')!;
    expect(dialog.getAttribute('aria-modal')).toBe('true');
    expect(element.querySelector('h2')?.textContent?.trim()).toBe('Reject application K7M2Q9X4VB');
    expect(element.querySelector('label')?.textContent).toBe('Reason for the rejection');
  });

  it('puts the focus in the reason field', async () => {
    const { textarea } = await render();

    expect(document.activeElement).toBe(textarea);
  });

  it.each(['', '   \n'])('requires a reason (%j)', async (value) => {
    const { element, type, submit, confirmed } = await render();
    type(value);

    await submit();

    expect(confirmed).not.toHaveBeenCalled();
    expect(element.querySelector('.field-error')?.textContent).toBe('This field is required.');
    expect(element.querySelector('textarea')?.getAttribute('aria-invalid')).toBe('true');
  });

  it('confirms with the trimmed reason', async () => {
    const { type, submit, confirmed } = await render();
    type('  Missing the mandatory experience ');

    await submit();

    expect(confirmed).toHaveBeenCalledWith('Missing the mandatory experience');
  });

  it('rejects a reason that is too long', async () => {
    const { element, type, submit, confirmed } = await render();
    type('x'.repeat(1001));

    await submit();

    expect(confirmed).not.toHaveBeenCalled();
    expect(element.querySelector('.field-error')?.textContent).toBe('This text is too long.');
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

  it('keeps the Tab key inside the dialog', async () => {
    const { element } = await render();
    const confirm = element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    confirm.focus();
    const event = new KeyboardEvent('keydown', { key: 'Tab', cancelable: true });

    element.dispatchEvent(event);

    expect(event.defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(element.querySelector('textarea'));
  });

  it('gives the focus back to the element that opened it when it closes', async () => {
    const opener = document.createElement('button');
    document.body.append(opener);
    opener.focus();
    const { fixture } = await render();

    fixture.destroy();

    expect(document.activeElement).toBe(opener);
    opener.remove();
  });
});
