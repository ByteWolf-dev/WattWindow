import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { App } from './app';
import { routes } from './app.routes';
import { AuthOptions } from './core/auth-options';
import { AuthService } from './core/auth.service';
import { LoginDto, UserDto } from './models/api.models';

describe('App', () => {
  const user = signal<UserDto | null>(null);
  const logout = vi.fn().mockResolvedValue(undefined);
  const options = { registrationOpen: signal(true), demo: signal<LoginDto | null>(null) };

  beforeEach(async () => {
    user.set({ id: 1, username: 'alice', createdAtUtc: '2026-12-07T10:00:00Z' });
    logout.mockClear();
    options.registrationOpen.set(true);
    options.demo.set(null);
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter(routes),
        { provide: AuthService, useValue: { user, isSignedIn: computed(() => user() !== null), logout } },
        { provide: AuthOptions, useValue: options },
      ],
    }).compileComponents();
  });

  const render = () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  };
  const hrefs = (el: HTMLElement) => [...el.querySelectorAll('nav a')].map((a) => a.getAttribute('href'));

  it('shows the app links, the username and sign out when signed in', () => {
    const { el } = render();
    expect(hrefs(el)).toEqual(['/dashboard', '/appliances', '/smart-plugs', '/runs', '/savings', '/achievements']);
    expect(el.querySelector('.account')?.textContent).toContain('alice');
  });

  it('shows only sign in and create account when signed out', () => {
    user.set(null);
    const { el } = render();
    expect(hrefs(el)).toEqual(['/login', '/register']);
    expect(el.querySelector('.account')).toBeNull();
  });

  it('signs out from the nav', () => {
    const { el } = render();
    el.querySelector<HTMLButtonElement>('.account button')!.click();
    expect(logout).toHaveBeenCalledOnce();
  });

  it('opens and closes the mobile menu', () => {
    const { fixture, el } = render();
    const toggle = el.querySelector<HTMLButtonElement>('.menu-toggle')!;
    toggle.click();
    fixture.detectChanges();
    expect(el.querySelector('nav')!.classList).toContain('open');
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    el.querySelector<HTMLAnchorElement>('nav a')!.click();
    fixture.detectChanges();
    expect(el.querySelector('nav')!.classList).not.toContain('open');
  });

  it('skips to the content without leaving the page', () => {
    const { el } = render();
    document.body.appendChild(el);
    const skip = el.querySelector<HTMLAnchorElement>('.skip-link')!;
    const event = new MouseEvent('click', { bubbles: true, cancelable: true });
    skip.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
    expect(document.activeElement).toBe(el.querySelector('main'));
    el.remove();
  });

  it('closes the mobile menu with Escape and returns focus to the menu button', () => {
    const { fixture, el } = render();
    document.body.appendChild(el);
    const toggle = el.querySelector<HTMLButtonElement>('.menu-toggle')!;
    toggle.click();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(el.querySelector('nav')!.classList).not.toContain('open');
    expect(document.activeElement).toBe(toggle);
    el.remove();
  });

  it('moves focus to the new page after navigating, not on the first load', async () => {
    const { fixture, el } = render();
    document.body.appendChild(el);
    const router = TestBed.inject(Router);
    const main = el.querySelector<HTMLElement>('main')!;
    expect(main.getAttribute('tabindex')).toBe('-1');
    await router.navigateByUrl('/nowhere');
    expect(document.activeElement).not.toBe(main);
    await router.navigateByUrl('/also-nowhere');
    expect(document.activeElement).toBe(main);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('h1')?.textContent).toBe('Page not found');
    expect(el.querySelector('app-empty-state a')?.getAttribute('href')).toBe('/dashboard');
    el.remove();
  });

  it('sends signed-out visitors to the login page with a return URL', async () => {
    user.set(null);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/runs');
    expect(router.url).toBe('/login?returnUrl=%2Fruns');
  });

  it('redirects the start page to the dashboard when signed in', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/');
    expect(router.url).toBe('/dashboard');
  });

  it('hides create account when registration is closed and marks the demo account', () => {
    user.set(null);
    options.registrationOpen.set(false);
    expect(hrefs(render().el)).toEqual(['/login']);

    options.demo.set({ username: 'demo', password: 'x' });
    user.set({ id: 2, username: 'demo', createdAtUtc: '2026-12-07T10:00:00Z' });
    expect(render().el.querySelector('.demo-banner')!.textContent).toContain('Demo account.');
    user.set({ id: 1, username: 'alice', createdAtUtc: '2026-12-07T10:00:00Z' });
    expect(render().el.querySelector('.demo-banner')).toBeNull();
  });
});
