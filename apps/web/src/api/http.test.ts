import { afterEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from './client';
import { ApiError, ConflictError, describeError, isConflict, request, route } from './http';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  });

afterEach(() => {
  clearCsrfToken();
  vi.restoreAllMocks();
});

describe('route', () => {
  it('fills and encodes path parameters from the OpenAPI contract', () => {
    expect(route('/api/projects/{id}/items/{itemId}', { id: 'a b', itemId: 'c/d' })).toBe(
      '/api/projects/a%20b/items/c%2Fd',
    );
    expect(() => route('/api/projects/{id}', {})).toThrow(/Missing route parameter/);
  });
});

describe('request', () => {
  it('parses JSON bodies, treats 204 as undefined and serialises queries', async () => {
    const fetchMock = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(json({ ok: 1 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));
    await expect(
      request<{ ok: number }>('/api/x', { query: { page: 2, skip: undefined } }),
    ).resolves.toEqual({ ok: 1 });
    expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/x?page=2');
    await expect(request<void>('/api/y')).resolves.toBeUndefined();
  });

  it('maps 409 to ConflictError with the current version', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      json(
        {
          type: 'https://movestack.local/problems/conflict',
          title: 'Changed',
          status: 409,
          currentVersion: 7,
        },
        409,
      ),
    );
    const error = await request('/api/projects/1').catch((e: unknown) => e);
    expect(isConflict(error)).toBe(true);
    expect((error as ConflictError).currentVersion).toBe(7);
  });

  it('maps validation problems to field errors and readable messages', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      json(
        { type: 'x/validation', title: 'Invalid', status: 400, errors: { quantity: ['Too many'] } },
        400,
      ),
    );
    const error = (await request('/api/projects/1').catch((e: unknown) => e)) as ApiError;
    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(400);
    expect(error.fieldErrors).toEqual({ quantity: ['Too many'] });
    expect(describeError(error)).toBe('Too many');
    expect(describeError(new Error('boom'))).toBe('boom');
    expect(describeError('x')).toBe('Something went wrong.');
  });

  it('survives non-JSON error bodies', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response('gateway down', { status: 502 }),
    );
    const error = (await request('/api/projects/1').catch((e: unknown) => e)) as ApiError;
    expect(error.status).toBe(502);
    expect(error.problem).toBeNull();
    expect(describeError(error)).toMatch(/502/);
  });
});
