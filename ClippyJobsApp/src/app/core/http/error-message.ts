import { TranslocoService } from '@jsverse/transloco';

const UNEXPECTED_ERROR_CODE = 'unexpected_error';
const SERVER_ERROR_STATUS = 500;

export interface ErrorMessage {
  message: string;
  correlationId?: string;
}

export interface ErrorKey {
  key: string;
  correlationId?: string;
}

export function describeErrorKey(
  transloco: TranslocoService,
  status: number,
  code: string | undefined,
  correlationId: string | undefined,
): ErrorKey {
  const key = findKnownKey(transloco, status, code);
  return key ? { key } : { key: `errors.${UNEXPECTED_ERROR_CODE}`, correlationId };
}

export function describeError(
  transloco: TranslocoService,
  status: number,
  code: string | undefined,
  correlationId: string | undefined,
): ErrorMessage {
  const { key, correlationId: reference } = describeErrorKey(
    transloco,
    status,
    code,
    correlationId,
  );
  return { message: transloco.translate(key), correlationId: reference };
}

function findKnownKey(transloco: TranslocoService, status: number, code: string | undefined) {
  if (!code || status === 0 || status >= SERVER_ERROR_STATUS) {
    return undefined;
  }
  const key = `errors.${code}`;
  return transloco.translate(key) === key ? undefined : key;
}
