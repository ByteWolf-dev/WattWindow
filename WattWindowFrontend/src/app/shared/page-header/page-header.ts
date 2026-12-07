import { Component, input } from '@angular/core';

/** Page title with an optional subtitle; buttons projected inside appear on the right. */
@Component({
  selector: 'app-page-header',
  template: `
    <div>
      <h1>{{ heading() }}</h1>
      @if (subtitle()) {
        <p class="muted">{{ subtitle() }}</p>
      }
    </div>
    <div class="actions"><ng-content /></div>
  `,
  styles: `
    :host { display: flex; flex-wrap: wrap; gap: 1rem; align-items: flex-end; justify-content: space-between; margin-bottom: 1.5rem; }
    h1 { margin: 0; font-size: 1.75rem; }
    p { margin: 0.25rem 0 0; }
    .actions { display: flex; gap: 0.5rem; }
  `,
})
export class PageHeader {
  readonly heading = input.required<string>();
  readonly subtitle = input<string>();
}
