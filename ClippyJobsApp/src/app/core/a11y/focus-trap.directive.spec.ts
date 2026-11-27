import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FocusTrapDirective } from './focus-trap.directive';

@Component({
  imports: [FocusTrapDirective],
  template: `
    <button id="opener" type="button">Open</button>
    @if (open()) {
      <div appFocusTrap>
        <button id="first" type="button">First</button>
        <button id="last" type="button">Last</button>
      </div>
    }
  `,
})
class HostComponent {
  open = signal(false);
}

describe('FocusTrapDirective', () => {
  async function setup() {
    const fixture = TestBed.createComponent(HostComponent);
    const root = fixture.nativeElement as HTMLElement;
    document.body.append(root);
    await fixture.whenStable();
    const opener = root.querySelector<HTMLElement>('#opener')!;
    opener.focus();
    fixture.componentInstance.open.set(true);
    await fixture.whenStable();
    return { fixture, root, opener };
  }

  function press(target: Element, shiftKey = false) {
    const event = new KeyboardEvent('keydown', {
      key: 'Tab',
      shiftKey,
      cancelable: true,
      bubbles: true,
    });
    target.dispatchEvent(event);
    return event;
  }

  afterEach(() => document.body.replaceChildren());

  it('wraps Tab from the last element to the first', async () => {
    const { root } = await setup();
    const last = root.querySelector<HTMLElement>('#last')!;
    last.focus();

    const event = press(last);

    expect(event.defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(root.querySelector('#first'));
  });

  it('wraps Shift+Tab from the first element to the last', async () => {
    const { root } = await setup();
    const first = root.querySelector<HTMLElement>('#first')!;
    first.focus();

    const event = press(first, true);

    expect(event.defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(root.querySelector('#last'));
  });

  it('leaves Tab alone in the middle of the dialog', async () => {
    const { root } = await setup();
    const first = root.querySelector<HTMLElement>('#first')!;
    first.focus();

    expect(press(first).defaultPrevented).toBe(false);
  });

  it('gives focus back to the element that opened it', async () => {
    const { fixture, root, opener } = await setup();
    root.querySelector<HTMLElement>('#first')!.focus();

    fixture.componentInstance.open.set(false);
    await fixture.whenStable();

    expect(document.activeElement).toBe(opener);
  });
});
