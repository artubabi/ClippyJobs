import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SheetComponent } from './sheet.component';

@Component({
  imports: [SheetComponent],
  template: '<app-sheet><p>Projected content</p></app-sheet>',
})
class HostComponent {}

describe('SheetComponent', () => {
  it('shows its content on a sheet with a decorative paperclip', async () => {
    const fixture = TestBed.createComponent(HostComponent);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('article')?.textContent).toContain('Projected content');
    expect(element.querySelector('svg.clip')?.getAttribute('aria-hidden')).toBe('true');
  });
});
