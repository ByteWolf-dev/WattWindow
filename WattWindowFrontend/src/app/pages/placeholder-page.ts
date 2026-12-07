import { Component, input } from '@angular/core';
import { EmptyState } from '../shared/empty-state/empty-state';
import { PageHeader } from '../shared/page-header/page-header';

// shortcut: one stand-in page for every route, replace each route's component when its feature is built.
@Component({
  selector: 'app-placeholder-page',
  imports: [PageHeader, EmptyState],
  template: `
    <app-page-header [heading]="heading()" [subtitle]="subtitle()" />
    <app-empty-state message="Nothing here yet." />
  `,
})
export class PlaceholderPage {
  // Filled from the route's data (withComponentInputBinding).
  readonly heading = input.required<string>();
  readonly subtitle = input<string>();
}
