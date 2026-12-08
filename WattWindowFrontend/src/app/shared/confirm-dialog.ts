import { Directive, ElementRef, afterNextRender, inject, output } from '@angular/core';

/**
 * An inline "are you sure?" box: announced as an alert dialog, focused when it opens so keyboard and
 * screen reader users land on the question, and closed with Escape like any dialog.
 */
@Directive({
  selector: '[appConfirmDialog]',
  host: { role: 'alertdialog', tabindex: '-1', class: 'confirm', '(keydown.escape)': 'dismiss.emit()' },
})
export class ConfirmDialog {
  readonly dismiss = output<void>();

  constructor() {
    const el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    afterNextRender(() => el.focus());
  }
}
