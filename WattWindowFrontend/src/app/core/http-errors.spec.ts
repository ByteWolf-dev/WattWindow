import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth.service';
import { authErrorInterceptor, errorMessage } from './http-errors';

const error = (status: number, error: unknown = null) => new HttpErrorResponse({ status, error });

describe('errorMessage', () => {
  it('turns every kind of failure into a sentence', () => {
    expect(errorMessage(error(0))).toMatch(/Cannot reach the server/);
    expect(errorMessage(error(429))).toMatch(/Too many attempts/);
    expect(errorMessage(error(409, 'Username already exists.'))).toBe('Username already exists.');
    expect(errorMessage(error(400, { title: 'One or more validation errors occurred.', errors: { Password: ['Too short.'], Username: ['Taken.'] } }))).toBe('Too short. Taken.');
    expect(errorMessage(error(404, { title: 'Not Found', detail: 'No such run.' }))).toBe('No such run.');
    expect(errorMessage(error(403, { title: 'Forbidden' }))).toBe('Forbidden');
    expect(errorMessage(error(500, { title: 'An error occurred while processing your request.' }))).toMatch(/server had a problem/);
    expect(errorMessage(error(502, '<html>Bad gateway</html>'))).toMatch(/server had a problem/);
    expect(errorMessage(new Error('boom'), 'Fallback')).toBe('Fallback');
  });
});

describe('authErrorInterceptor', () => {
  const sessionExpired = vi.fn();
  let http: HttpClient;
  let mock: HttpTestingController;

  beforeEach(() => {
    sessionExpired.mockReset();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authErrorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { sessionExpired } },
      ],
    });
    http = TestBed.inject(HttpClient);
    mock = TestBed.inject(HttpTestingController);
  });

  const fail = async (url: string, status: number) => {
    const result = firstValueFrom(http.get(url)).catch((e: unknown) => e);
    mock.expectOne(url).flush(null, { status, statusText: 'Error' });
    return result;
  };

  it('signs out on a 401 from the API and still passes the error on', async () => {
    expect(await fail('/api/appliance', 401)).toBeInstanceOf(HttpErrorResponse);
    expect(sessionExpired).toHaveBeenCalledOnce();
  });

  it('ignores 401 from the auth endpoints and other errors', async () => {
    await fail('/api/auth/me', 401);
    await fail('/api/auth/login', 401);
    await fail('/api/appliance', 403);
    await fail('/api/appliance', 500);
    expect(sessionExpired).not.toHaveBeenCalled();
  });
});
