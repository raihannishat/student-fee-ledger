import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, networkErrorMessage, request } from './client';

afterEach(() => vi.unstubAllGlobals());

async function failure(promise: Promise<unknown>): Promise<ApiError> {
  try {
    await promise;
  } catch (error) {
    if (error instanceof ApiError) return error;
    throw error;
  }
  throw new Error('Expected the request to fail');
}

function stubFetch(impl: () => Promise<Response>) {
  vi.stubGlobal('fetch', vi.fn(impl));
}

describe('request', () => {
  it('turns problem details into a readable ApiError', async () => {
    stubFetch(
      async () =>
        new Response(
          JSON.stringify({
            title: 'Amount 500 is more than the remaining due of 200.',
            status: 422,
            code: 'AMOUNT_EXCEEDS_DUE',
            due: 200,
          }),
          { status: 422, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    );

    const error = await failure(request('/x'));
    expect(error.code).toBe('AMOUNT_EXCEEDS_DUE');
    expect(error.message).toContain('remaining due');
    expect(error.details.due).toBe(200);
  });

  it('exposes field errors', async () => {
    stubFetch(
      async () =>
        new Response(
          JSON.stringify({
            title: 'Some fields are invalid.',
            code: 'VALIDATION_FAILED',
            errors: { mobile: ['Bad number'] },
          }),
          {
            status: 400,
          },
        ),
    );

    const error = await failure(request('/x'));
    expect(error.fieldError('mobile')).toBe('Bad number');
  });

  it('explains when the server cannot be reached', async () => {
    stubFetch(async () => {
      throw new TypeError('Failed to fetch');
    });

    const error = await failure(request('/x'));
    expect(error.code).toBe('NETWORK_ERROR');
    expect(error.message).toBe(networkErrorMessage);
  });

  it('falls back to a generic message when the body is not JSON', async () => {
    stubFetch(async () => new Response('<html>Bad Gateway</html>', { status: 502 }));

    const error = await failure(request('/x'));
    expect(error.message).toMatch(/not available/);
  });

  it('adds the request id to server errors so it can be found in the logs', async () => {
    stubFetch(
      async () =>
        new Response(
          JSON.stringify({ title: 'Something went wrong on the server.', code: 'INTERNAL_ERROR', requestId: 'req-42' }),
          {
            status: 500,
          },
        ),
    );

    const error = await failure(request('/x'));
    expect(error.message).toBe('Something went wrong on the server. Reference: req-42');
  });

  it('sends the idempotency key header', async () => {
    const fetchMock = vi.fn(async () => new Response('{}', { status: 201 }));
    vi.stubGlobal('fetch', fetchMock);

    await request('/x', { method: 'POST', body: { a: 1 }, idempotencyKey: 'abc' });
    const init = (fetchMock.mock.calls[0] as unknown as [string, RequestInit])[1];
    expect((init.headers as Record<string, string>)['Idempotency-Key']).toBe('abc');
  });
});
