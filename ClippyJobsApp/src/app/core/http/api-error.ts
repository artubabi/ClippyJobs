export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
    readonly correlationId: string | undefined,
    readonly fieldErrors: Record<string, string[]>,
  ) {
    super(code ?? 'api_error');
  }
}
