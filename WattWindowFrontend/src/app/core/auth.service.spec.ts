import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { AuthService } from './auth.service';

const user = { id: 1, username: 'alice', createdAtUtc: '2026-12-07T10:00:00Z' };
const tick = () => new Promise((r) => setTimeout(r));

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  // Answers the next request, which the service only sends after the previous one resolved.
  const answer = async (method: string, url: string, body: object | string | null, status = 200) => {
    await tick();
    const req = http.expectOne({ method, url });
    if (status === 200) req.flush(body);
    else req.flush(body, { status, statusText: 'Error' });
    return req;
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('init gets a CSRF token, then the signed-in user', async () => {
    const done = auth.init();
    await answer('GET', '/api/auth/csrf', { token: 't' });
    await answer('GET', '/api/auth/me', user);
    await done;
    expect(auth.user()).toEqual(user);
    expect(auth.isSignedIn()).toBe(true);
  });

  it('init leaves the user signed out on 401 or when the backend is down', async () => {
    let done = auth.init();
    await answer('GET', '/api/auth/csrf', { token: 't' });
    await answer('GET', '/api/auth/me', null, 401);
    await done;
    expect(auth.isSignedIn()).toBe(false);

    done = auth.init();
    await tick();
    http.expectOne('/api/auth/csrf').error(new ProgressEvent('error'));
    await expect(done).resolves.toBeUndefined();
    expect(auth.isSignedIn()).toBe(false);
  });

  it('login stores the user and fetches a new CSRF token for them', async () => {
    const done = auth.login({ username: 'alice', password: 'correct horse battery' });
    const login = await answer('POST', '/api/auth/login', user);
    expect(login.request.body).toEqual({ username: 'alice', password: 'correct horse battery' });
    await answer('GET', '/api/auth/csrf', { token: 't2' });
    await done;
    expect(auth.user()).toEqual(user);
  });

  it('a failed login keeps the user signed out and passes the error on', async () => {
    const done = auth.login({ username: 'alice', password: 'wrong password!' });
    await answer('POST', '/api/auth/login', 'Invalid username or password.', 401);
    await expect(done).rejects.toBeInstanceOf(HttpErrorResponse);
    expect(auth.isSignedIn()).toBe(false);
  });

  it('register creates the account and then logs in', async () => {
    const done = auth.register({ username: 'alice', password: 'correct horse battery' });
    await answer('POST', '/api/auth/register', user);
    await answer('POST', '/api/auth/login', user);
    await answer('GET', '/api/auth/csrf', { token: 't' });
    await done;
    expect(auth.isSignedIn()).toBe(true);
  });

  it('logout clears the user, refreshes CSRF and goes to the login page, even if the request fails', async () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const done = auth.login({ username: 'alice', password: 'correct horse battery' });
    await answer('POST', '/api/auth/login', user);
    await answer('GET', '/api/auth/csrf', {});
    await done;

    const out = auth.logout();
    await answer('POST', '/api/auth/logout', null, 500);
    await answer('GET', '/api/auth/csrf', {});
    await expect(out).rejects.toBeInstanceOf(HttpErrorResponse);
    expect(auth.isSignedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], {});
  });

  it('an expired session signs out and remembers where the user was', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const done = auth.login({ username: 'alice', password: 'correct horse battery' });
    await answer('POST', '/api/auth/login', user);
    await answer('GET', '/api/auth/csrf', {});
    await done;

    const expired = auth.sessionExpired('/runs');
    await answer('GET', '/api/auth/csrf', {});
    await expired;
    expect(auth.isSignedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/runs' } });

    await auth.sessionExpired('/runs'); // already signed out: nothing more happens
    expect(navigate).toHaveBeenCalledTimes(1);
  });
});
