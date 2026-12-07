import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { App } from './app';
import { routes } from './app.routes';
import { AuthService } from './core/auth.service';
import { UserDto } from './models/api.models';

describe('App', () => {
  const user = signal<UserDto | null>(null);
  const logout = vi.fn().mockResolvedValue(undefined);

  beforeEach(async () => {
    user.set({ id: 1, username: 'alice', createdAtUtc: '2026-12-07T10:00:00Z' });
    logout.mockClear();
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter(routes),
        { provide: AuthService, useValue: { user, isSignedIn: computed(() => user() !== null), logout } },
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
});
