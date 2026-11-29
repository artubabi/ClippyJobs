export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
    readonly correlationId: string | undefined,
    readonly fieldErrors: Record<string, string[]>,
    /** From the `Retry-After` header of a `429`, in seconds. */
    readonly retryAfterSeconds?: number,
  ) {
    super(code ?? 'api_error');
  }
}
