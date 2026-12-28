import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { ApiError } from '../http/api-error';
import { API_BASE_URL } from '../http/backend-urls';
import { AuthService } from './auth.service';

const PUBLIC_API_PREFIX = `${API_BASE_URL}/public/`;

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const requiresToken =
    request.url.startsWith(`${API_BASE_URL}/`) && !request.url.startsWith(PUBLIC_API_PREFIX);
  if (!requiresToken) {
    return next(request);
  }

  const auth = inject(AuthService);
  const token = auth.accessToken();
  const authorized = token
    ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : request;

  return next(authorized).pipe(
    catchError((error: unknown) => {
      // A late answer to an older token says nothing about the current session.
      const isCurrent = token !== undefined && token === auth.accessToken();
      if (isCurrent && error instanceof ApiError && error.status === 401) {
        void auth.logout();
      }
      return throwError(() => error);
    }),
  );
};
