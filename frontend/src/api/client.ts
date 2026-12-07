import { apiBaseUrl } from '../config';

/** Every failed call ends up as an ApiError with a message that can be shown to the user as-is. */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly details: Record<string, unknown>;

  constructor(
    status: number,
    code: string,
    message: string,
    fieldErrors: Record<string, string[]> = {},
    details: Record<string, unknown> = {},
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.fieldErrors = fieldErrors;
    this.details = details;
  }

  fieldError(field: string): string | undefined {
    return this.fieldErrors[field]?.[0];
  }
}

const fallbackMessages: Record<number, string> = {
  429: 'Too many requests. Please wait a moment and try again.',
  400: 'Some of the information is not valid.',
  404: 'That record could not be found. It may have been removed.',
  409: 'This conflicts with existing data.',
  422: 'This request cannot be completed.',
  500: 'The server had a problem. Please try again.',
  502: 'The server is not available right now. Please try again shortly.',
  503: 'The server is not available right now. Please try again shortly.',
};

export const networkErrorMessage =
  'Cannot reach the server. Check your connection or that the backend is running, then try again.';

export async function toApiError(response: Response): Promise<ApiError> {
  let body: Record<string, unknown> = {};
  try {
    body = await response.json();
  } catch {
    // Not JSON (e.g. a proxy error page). Fall back to a generic message.
  }

  const code = typeof body.code === 'string' ? body.code : `HTTP_${response.status}`;
  const title = typeof body.title === 'string' && body.title ? body.title : undefined;
  let message = title ?? fallbackMessages[response.status] ?? `Request failed (${response.status}).`;
  // For server faults, give the cashier a reference that matches the server log line.
  const requestId = typeof body.requestId === 'string' ? body.requestId : response.headers.get('X-Request-Id');
  if (response.status >= 500 && requestId) message = `${message} Reference: ${requestId}`;
  const fieldErrors = (body.errors as Record<string, string[]>) ?? {};
  const standard = new Set(['type', 'title', 'status', 'code', 'errors', 'traceId', 'requestId']);
  const details = Object.fromEntries(Object.entries(body).filter(([key]) => !standard.has(key)));
  return new ApiError(response.status, code, message, fieldErrors, details);
}

interface RequestOptions {
  method?: string;
  body?: unknown;
  idempotencyKey?: string;
  signal?: AbortSignal;
}

export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (options.idempotencyKey) headers['Idempotency-Key'] = options.idempotencyKey;

  let response: Response;
  try {
    response = await fetch(`${apiBaseUrl}${path}`, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: options.signal,
    });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    throw new ApiError(0, 'NETWORK_ERROR', networkErrorMessage);
  }

  if (!response.ok) throw await toApiError(response);
  if (response.status === 204) return undefined as T;
  return (await response.json()) as T;
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}
