import { Component, input } from '@angular/core';

/** Shown in place of a list or chart that has nothing to show yet. */
@Component({
  selector: 'app-empty-state',
  template: `
    <p class="title">{{ message() }}</p>
    <ng-content />
  `,
  host: { class: 'card' },
  styles: `
    :host { display: block; text-align: center; padding: 2.5rem 1rem; }
    .title { margin: 0 0 0.5rem; font-weight: 600; }
  `,
})
export class EmptyState {
  readonly message = input.required<string>();
}
