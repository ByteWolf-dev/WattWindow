import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ConfirmDialog } from './confirm-dialog';

@Component({
  imports: [ConfirmDialog],
  template: `
    <button type="button" (click)="open.set(true)">Delete</button>
    @if (open()) {
      <div appConfirmDialog (dismiss)="open.set(false)" aria-label="Delete it"><p>Sure?</p><button type="button">Yes</button></div>
    }
  `,
})
class Host {
  readonly open = signal(false);
}

describe('ConfirmDialog', () => {
  it('is an alert dialog that takes focus and closes with Escape', async () => {
    const fixture = TestBed.createComponent(Host);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    el.querySelector('button')!.click();
    await fixture.whenStable();
    fixture.detectChanges();

    const dialog = el.querySelector<HTMLElement>('[appConfirmDialog]')!;
    expect(dialog.getAttribute('role')).toBe('alertdialog');
    expect(dialog.classList).toContain('confirm');
    expect(document.activeElement).toBe(dialog);

    dialog.querySelector('button')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    expect(el.querySelector('[appConfirmDialog]')).toBeNull();
    fixture.nativeElement.remove();
  });
});
