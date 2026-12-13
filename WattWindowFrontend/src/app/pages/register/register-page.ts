import { Component, inject, input, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { safeReturnUrl } from '../../core/auth.guards';
import { AuthOptions } from '../../core/auth-options';
import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../core/http-errors';

// Same rules as the backend's RegisterDto.
const sameAsPassword = (control: AbstractControl): ValidationErrors | null =>
  control.value === control.parent?.get('password')?.value ? null : { mismatch: true };

@Component({
  selector: 'app-register-page',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    @if (!options.registrationOpen()) {
      <section class="card auth-card">
        <h1>Create account</h1>
        <p>Registration is currently closed.</p>
        <a class="button" routerLink="/login">Sign in</a>
      </section>
    } @else {
    <form class="card auth-card" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <h1>Create account</h1>

      <label>
        Username
        <input formControlName="username" autocomplete="username" autofocus />
      </label>
      @if (form.controls.username.touched && form.controls.username.invalid) {
        <p class="error">3–50 characters: letters, digits, _ and -.</p>
      }

      <label>
        Password
        <input formControlName="password" type="password" autocomplete="new-password" (input)="form.controls.confirm.updateValueAndValidity()" />
      </label>
      @if (form.controls.password.touched && form.controls.password.invalid) {
        <p class="error">At least 12 characters (at most 128).</p>
      }

      <label>
        Repeat password
        <input formControlName="confirm" type="password" autocomplete="new-password" />
      </label>
      @if (form.controls.confirm.touched && form.controls.confirm.invalid) {
        <p class="error">The passwords do not match.</p>
      }

      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }

      <p class="muted">What is stored and how to delete it: <a routerLink="/legal">privacy policy</a>.</p>
      <button type="submit" [disabled]="busy()">{{ busy() ? 'Creating account…' : 'Create account' }}</button>
      <p class="muted">Already registered? <a routerLink="/login" [queryParams]="{ returnUrl: returnUrl() }">Sign in</a></p>
    </form>
    }
  `,
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly returnUrl = input<string>();
  protected readonly options = inject(AuthOptions);

  protected readonly form = inject(NonNullableFormBuilder).group({
    username: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(50), Validators.pattern(/^[a-zA-Z0-9_-]+$/)]],
    password: ['', [Validators.required, Validators.minLength(12), Validators.maxLength(128)]],
    confirm: ['', [Validators.required, sameAsPassword]],
  });
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const { username, password } = this.form.getRawValue();
    try {
      await this.auth.register({ username, password });
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
