import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from './auth.service';

/** A 401 from any API call outside /auth means the session is gone: back to the login page. */
export const authErrorInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return next(req).pipe(
    catchError((err: unknown) => {
      if (err instanceof HttpErrorResponse && err.status === 401 && !req.url.startsWith(`${environment.apiUrl}/auth/`)) {
        void auth.sessionExpired(router.url);
      }
      return throwError(() => err);
    }),
  );
};

/** A sentence for the user from any failed request: plain-text bodies, ProblemDetails, validation errors. */
export function errorMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (!(err instanceof HttpErrorResponse)) return fallback;
  if (err.status === 0) return 'Cannot reach the server. Check your connection and try again.';
  if (err.status === 429) return 'Too many attempts. Please wait a minute and try again.';
  const body: unknown = err.error;
  if (typeof body === 'string' && body.trim() && !body.trimStart().startsWith('<')) return body.trim();
  if (body && typeof body === 'object') {
    const problem = body as { errors?: Record<string, string[]>; detail?: string; title?: string };
    if (problem.errors) return Object.values(problem.errors).flat().join(' ');
    if (problem.detail) return problem.detail;
    if (err.status < 500 && problem.title) return problem.title;
  }
  if (err.status >= 500) return 'The server had a problem. Please try again later.';
  return fallback;
}
