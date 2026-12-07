import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { LoginDto, RegisterDto, UserDto } from '../models/api.models';

/**
 * Who is signed in. The session itself is the backend's HttpOnly auth cookie; this only mirrors it.
 * The backend checks a CSRF token on every POST/PUT/DELETE. GET /auth/csrf sets the XSRF-TOKEN cookie,
 * and HttpClient copies it into the X-XSRF-TOKEN header. The token is tied to the signed-in user,
 * so it is fetched again whenever that changes.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly url = `${environment.apiUrl}/auth`;
  private readonly currentUser = signal<UserDto | null>(null);

  readonly user = this.currentUser.asReadonly();
  readonly isSignedIn = computed(() => this.currentUser() !== null);

  /** Runs before the first navigation. Never throws, so the app still starts when the backend is down. */
  async init(): Promise<void> {
    try {
      await this.refreshCsrf();
      this.currentUser.set(await firstValueFrom(this.http.get<UserDto>(`${this.url}/me`)));
    } catch {
      this.currentUser.set(null);
    }
  }

  async login(credentials: LoginDto): Promise<void> {
    const user = await firstValueFrom(this.http.post<UserDto>(`${this.url}/login`, credentials));
    this.currentUser.set(user);
    await this.refreshCsrf();
  }

  /** The backend does not sign new users in, so registering logs in with the same credentials. */
  async register(details: RegisterDto): Promise<void> {
    await firstValueFrom(this.http.post<UserDto>(`${this.url}/register`, details));
    await this.login(details);
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post<void>(`${this.url}/logout`, null));
    } finally {
      // Signed out locally even if the request failed: the cookie expires on its own.
      await this.signedOut('/login');
    }
  }

  /** The server answered 401: the session expired or was revoked. */
  async sessionExpired(returnUrl: string): Promise<void> {
    if (!this.isSignedIn()) return;
    await this.signedOut('/login', returnUrl);
  }

  private async signedOut(to: string, returnUrl?: string): Promise<void> {
    this.currentUser.set(null);
    await this.refreshCsrf().catch(() => undefined);
    await this.router.navigate([to], returnUrl ? { queryParams: { returnUrl } } : {});
  }

  private async refreshCsrf(): Promise<void> {
    await firstValueFrom(this.http.get(`${this.url}/csrf`));
  }
}
