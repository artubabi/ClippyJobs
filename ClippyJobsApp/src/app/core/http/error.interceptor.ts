import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { catchError, throwError } from 'rxjs';
import { NotificationService } from '../notifications/notification.service';
import { ApiError } from './api-error';
import { isBackendRequest } from './backend-urls';
import { CORRELATION_ID_HEADER } from './correlation-id.interceptor';
import { describeError } from './error-message';
import { NOTIFY_ON_ERROR } from './notify-on-error';
import { ProblemDetails } from './problem-details';

export const errorInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isBackendRequest(request.url)) {
    return next(request);
  }

  const transloco = inject(TranslocoService);
  const notifications = inject(NotificationService);

  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }

      const problem = (error.error ?? {}) as ProblemDetails;
      const correlationId =
        problem.correlationId ?? request.headers.get(CORRELATION_ID_HEADER) ?? undefined;
      if (request.context.get(NOTIFY_ON_ERROR)) {
        const described = describeError(transloco, error.status, problem.code, correlationId);
        notifications.error(described.message, described.correlationId);
      }

      return throwError(
        () =>
          new ApiError(
            error.status,
            problem.code,
            correlationId,
            problem.errors ?? {},
            retryAfter(error),
          ),
      );
    }),
  );
};

function retryAfter(error: HttpErrorResponse) {
  const seconds = Number(error.headers?.get('Retry-After'));
  return Number.isInteger(seconds) && seconds > 0 ? seconds : undefined;
}
