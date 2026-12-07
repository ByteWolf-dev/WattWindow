import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';

import { routes } from './app.routes';
import { AuthService } from './core/auth.service';
import { authErrorInterceptor } from './core/http-errors';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    // HttpClient's built-in XSRF support copies the XSRF-TOKEN cookie into the X-XSRF-TOKEN header the backend checks.
    provideHttpClient(withFetch(), withInterceptors([authErrorInterceptor])),
    // CSRF token and current user are known before the first route guard runs.
    provideAppInitializer(() => inject(AuthService).init()),
  ],
};
