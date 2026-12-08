import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { safeReturnUrl } from '../../core/auth.guards';
import { AuthOptions } from '../../core/auth-options';
import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../core/http-errors';
import { LoginDto } from '../../models/api.models';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    @if (options.demo(); as demo) {
      <section class="card auth-card intro" aria-labelledby="intro-title">
        <h1 id="intro-title">WattWindow demo</h1>
        <p>
          WattWindow runs appliances like the dishwasher, the washing machine or an EV charger in the cheapest
          hours of the day. It reads the hourly Austrian electricity prices, finds the cheapest window for each
          appliance and switches its smart plug on and off at the right time.
        </p>
        <p class="muted">
          This is a portfolio demo with one shared account. The plugs are simulated, the past runs are sample data,
          and everything is reset every night. The electricity prices are real.
        </p>
        <button type="button" [disabled]="busy()" (click)="useDemo(demo)">Try the demo</button>
      </section>
    }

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
      @if (options.registrationOpen()) {
        <p class="muted">No account yet? <a routerLink="/register" [queryParams]="{ returnUrl: returnUrl() }">Create one</a></p>
      }

    </form>
  `,
  styles: `
    .intro {
      margin-bottom: 1rem;
    }
    .intro h1 {
      font-size: 1.35rem;
    }
    .intro button {
      width: 100%;
    }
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

  protected useDemo(credentials: LoginDto): Promise<void> {
    this.form.setValue(credentials);
    return this.submit();
  }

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
