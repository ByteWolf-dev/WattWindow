import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { EmptyState } from '../shared/empty-state/empty-state';
import { PageHeader } from '../shared/page-header/page-header';

@Component({
  selector: 'app-not-found-page',
  imports: [PageHeader, EmptyState, RouterLink],
  template: `
    <app-page-header heading="Page not found" />
    <app-empty-state message="This page does not exist.">
      <p class="muted">The link may be old or mistyped.</p>
      <a class="button" [routerLink]="auth.isSignedIn() ? '/dashboard' : '/login'">{{ auth.isSignedIn() ? 'Go to the dashboard' : 'Sign in' }}</a>
    </app-empty-state>
  `,
})
export class NotFoundPage {
  protected readonly auth = inject(AuthService);
}
