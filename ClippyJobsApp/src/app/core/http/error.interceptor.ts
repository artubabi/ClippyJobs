import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { catchError, throwError } from 'rxjs';
import { NotificationService } from '../notifications/notification.service';
import { ApiError } from './api-error';
import { isBackendRequest } from './backend-urls';
import { CORRELATION_ID_HEADER } from './correlation-id.interceptor';
import { NOTIFY_ON_ERROR } from './notify-on-error';
import { ProblemDetails } from './problem-details';

const UNEXPECTED_ERROR_CODE = 'unexpected_error';
const SERVER_ERROR_STATUS = 500;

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
      const message = findTranslation(transloco, error.status, problem.code);

      if (request.context.get(NOTIFY_ON_ERROR)) {
        if (message) {
          notifications.error(message);
        } else {
          notifications.error(
            transloco.translate(`errors.${UNEXPECTED_ERROR_CODE}`),
            correlationId,
          );
        }
      }

      return throwError(
        () => new ApiError(error.status, problem.code, correlationId, problem.errors ?? {}),
      );
    }),
  );
};

function findTranslation(transloco: TranslocoService, status: number, code: string | undefined) {
  if (!code || status === 0 || status >= SERVER_ERROR_STATUS) {
    return undefined;
  }
  const key = `errors.${code}`;
  const message = transloco.translate(key);
  return message === key ? undefined : message;
}
