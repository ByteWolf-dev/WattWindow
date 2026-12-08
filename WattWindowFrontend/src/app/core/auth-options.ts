import { httpResource } from '@angular/common/http';
import { Injectable, computed } from '@angular/core';
import { AuthOptionsDto } from '../models/api.models';

/** What the backend offers signed-out visitors: registration (closed on the public demo) and the demo login. */
@Injectable({ providedIn: 'root' })
export class AuthOptions {
  private readonly options = httpResource<AuthOptionsDto>(() => '/api/auth/options');

  /** Hidden until the backend answers, so the public demo never flashes a "Create account" link. */
  readonly registrationOpen = computed(() =>
    this.options.hasValue() ? this.options.value().registrationOpen : this.options.status() === 'error',
  );
  readonly demo = computed(() => (this.options.hasValue() ? this.options.value().demo : null));
}
