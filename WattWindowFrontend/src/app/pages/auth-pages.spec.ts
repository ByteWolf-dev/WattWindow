import { HttpErrorResponse } from '@angular/common/http';
import { Type, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AuthOptions } from '../core/auth-options';
import { AuthService } from '../core/auth.service';
import { LoginDto } from '../models/api.models';
import { LoginPage } from './login/login-page';
import { RegisterPage } from './register/register-page';

describe('sign-in and register pages', () => {
  const auth = { login: vi.fn(), register: vi.fn() };
  const options = { registrationOpen: signal(true), demo: signal<LoginDto | null>(null) };
  let navigate: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    auth.login.mockReset().mockResolvedValue(undefined);
    auth.register.mockReset().mockResolvedValue(undefined);
    options.registrationOpen.set(true);
    options.demo.set(null);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }, { provide: AuthOptions, useValue: options }],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true) as never;
  });

  const open = <T>(type: Type<T>, returnUrl?: string) => {
    const fixture = TestBed.createComponent(type);
    if (returnUrl) fixture.componentRef.setInput('returnUrl', returnUrl);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  };
  const fill = (el: HTMLElement, name: string, value: string) => {
    const input = el.querySelector<HTMLInputElement>(`[formControlName=${name}]`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const submit = async (fixture: ComponentFixture<unknown>) => {
    (fixture.nativeElement as HTMLElement).querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    fixture.detectChanges();
  };
  const errors = (el: HTMLElement) => [...el.querySelectorAll('.error')].map((e) => e.textContent!.trim());

  it('sign-in: labels every field, checks input and goes back to where the user came from', async () => {
    const { fixture, el } = open(LoginPage, '/runs');
    // Every input sits inside its label, so it has an accessible name.
    expect([...el.querySelectorAll('input')].every((i) => i.closest('label'))).toBe(true);

    await submit(fixture);
    expect(errors(el)).toEqual(['Enter your username.', 'Enter your password.']);
    expect(auth.login).not.toHaveBeenCalled();

    fill(el, 'username', 'alice');
    fill(el, 'password', 'secret');
    await submit(fixture);
    expect(auth.login).toHaveBeenCalledWith({ username: 'alice', password: 'secret' });
    expect(navigate).toHaveBeenCalledWith('/runs');
  });

  it('sign-in: shows the server message and never redirects to another site', async () => {
    auth.login.mockRejectedValueOnce(new HttpErrorResponse({ status: 401, error: 'Invalid username or password.' }));
    const { fixture, el } = open(LoginPage, '//evil.example');
    fill(el, 'username', 'alice');
    fill(el, 'password', 'wrong');
    await submit(fixture);
    expect(el.querySelector('[role=alert]')!.textContent!.trim()).toBe('Invalid username or password.');
    expect(navigate).not.toHaveBeenCalled();
    expect(el.querySelector<HTMLButtonElement>('button[type=submit]')!.disabled).toBe(false);

    await submit(fixture);
    expect(navigate).toHaveBeenCalledWith('/dashboard');
  });

  it('register: same rules as the backend, then signs in', async () => {
    const { fixture, el } = open(RegisterPage);
    fill(el, 'username', 'a!');
    fill(el, 'password', 'short');
    fill(el, 'confirm', 'other');
    await submit(fixture);
    expect(errors(el)).toEqual(['3–50 characters: letters, digits, _ and -.', 'At least 12 characters (at most 128).', 'The passwords do not match.']);
    expect(auth.register).not.toHaveBeenCalled();

    fill(el, 'username', 'new_user');
    fill(el, 'password', 'correct horse battery');
    fill(el, 'confirm', 'correct horse battery');
    fixture.detectChanges();
    expect(errors(el)).toEqual([]);
    await submit(fixture);
    expect(auth.register).toHaveBeenCalledWith({ username: 'new_user', password: 'correct horse battery' });
    expect(navigate).toHaveBeenCalledWith('/dashboard');
  });

  it('register: shows a taken username', async () => {
    auth.register.mockRejectedValueOnce(new HttpErrorResponse({ status: 409, error: 'Username is already taken.' }));
    const { fixture, el } = open(RegisterPage);
    fill(el, 'username', 'alice');
    fill(el, 'password', 'correct horse battery');
    fill(el, 'confirm', 'correct horse battery');
    await submit(fixture);
    expect(el.querySelector('[role=alert]')!.textContent!.trim()).toBe('Username is already taken.');
  });

  it('sign-in: the demo button fills in the demo login where the backend has one', () => {
    const plain = open(LoginPage, '/savings');
    expect(plain.el.textContent).not.toContain('Try the demo');
    expect(plain.el.textContent).toContain('Create one');

    options.demo.set({ username: 'demo', password: 'demo-password' });
    options.registrationOpen.set(false);
    const demo = open(LoginPage, '/savings');
    expect(demo.el.textContent).not.toContain('Create one');
    [...demo.el.querySelectorAll('button')].find((b) => b.textContent!.includes('Try the demo'))!.click();
    const value = (name: string) => demo.el.querySelector<HTMLInputElement>(`[formControlName=${name}]`)!.value;
    expect([value('username'), value('password')]).toEqual(['demo', 'demo-password']);
    expect(auth.login).not.toHaveBeenCalled();
  });

  it('register: shows no form while registration is closed', () => {
    options.registrationOpen.set(false);
    const { el } = open(RegisterPage);
    expect(el.querySelector('form')).toBeNull();
    expect(el.textContent).toContain('Registration is currently closed.');
    expect(el.querySelector('a')!.getAttribute('href')).toBe('/login');
  });
});
