import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { safeReturnUrl } from '../../core/auth.guards';
import { AuthOptions } from '../../core/auth-options';
import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../core/http-errors';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <form class="card auth-card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <h1>Sign in</h1>

      <label>
        Username
        <input formControlName="username" autocomplete="username" autofocus />
      </label>
      @if (form.controls.username.touched && form.controls.username.invalid) {
        <p class="error">Enter your username.</p>
      }

      <label>
        Password
        <input formControlName="password" type="password" autocomplete="current-password" />
      </label>
      @if (form.controls.password.touched && form.controls.password.invalid) {
        <p class="error">Enter your password.</p>
      }

      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }

      <button type="submit" [disabled]="busy()">{{ busy() ? 'Signing in…' : 'Sign in' }}</button>
      @if (options.demo(); as demo) {
        <button type="button" class="secondary" (click)="form.setValue(demo)">Try the demo</button>
      }
      @if (options.registrationOpen()) {
        <p class="muted">No account yet? <a routerLink="/register" [queryParams]="{ returnUrl: returnUrl() }">Create one</a></p>
      }
    </form>
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** From ?returnUrl=, set by the auth guard. */
  readonly returnUrl = input<string>();

  protected readonly form = inject(NonNullableFormBuilder).group({
    username: ['', [Validators.required, Validators.maxLength(50)]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly options = inject(AuthOptions);


  async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set('');
    try {
      await this.auth.login(this.form.getRawValue());
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
