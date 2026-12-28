import { ApiError } from '../../core/http/api-error';

const RATE_LIMITED_STATUS = 429;
const REJECTED_STATUSES = [400, 401];

/** The translation key for a failed step of the sign-in. `rejectedKey` is for an answer that refuses what was sent. */
export function loginErrorKey(error: unknown, rejectedKey: string) {
  if (error instanceof ApiError && error.status === RATE_LIMITED_STATUS) {
    return 'errors.rate_limit.exceeded';
  }
  if (error instanceof ApiError && !REJECTED_STATUSES.includes(error.status)) {
    return 'errors.unexpected_error';
  }
  return rejectedKey;
}
