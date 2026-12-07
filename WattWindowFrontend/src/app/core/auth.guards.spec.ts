import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { authGuard, guestGuard, safeReturnUrl } from './auth.guards';
import { AuthService } from './auth.service';

describe('auth guards', () => {
  const signedIn = signal(false);

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { isSignedIn: computed(() => signedIn()) } }],
    });
  });

  const run = (guard: () => unknown) => TestBed.runInInjectionContext(guard);
  const url = (result: unknown) => TestBed.inject(Router).serializeUrl(result as UrlTree);
  const state = { url: '/runs?month=12' } as RouterStateSnapshot;

  it('authGuard lets signed-in users through and sends others to login with a return URL', () => {
    signedIn.set(true);
    expect(run(() => authGuard({} as ActivatedRouteSnapshot, state))).toBe(true);
    signedIn.set(false);
    expect(url(run(() => authGuard({} as ActivatedRouteSnapshot, state)))).toBe('/login?returnUrl=%2Fruns%3Fmonth%3D12');
  });

  it('guestGuard sends signed-in users to the dashboard', () => {
    signedIn.set(false);
    expect(run(() => guestGuard({} as ActivatedRouteSnapshot, state))).toBe(true);
    signedIn.set(true);
    expect(url(run(() => guestGuard({} as ActivatedRouteSnapshot, state)))).toBe('/dashboard');
  });

  it('safeReturnUrl only allows paths inside the app', () => {
    expect(safeReturnUrl('/runs?month=12')).toBe('/runs?month=12');
    for (const bad of [undefined, null, '', 'https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)']) {
      expect(safeReturnUrl(bad)).toBe('/dashboard');
    }
  });
});
