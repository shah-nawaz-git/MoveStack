import { afterEach, expect, test, vi } from 'vitest';
import { clearCsrfToken, csrfFetchMiddleware } from './client';

const jsonResponse = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  });

afterEach(() => {
  clearCsrfToken();
  vi.restoreAllMocks();
});

test('attaches an antiforgery token to unsafe requests', async () => {
  const fetchMock = vi
    .spyOn(globalThis, 'fetch')
    .mockResolvedValueOnce(jsonResponse({ token: 'csrf-one' }))
    .mockResolvedValueOnce(jsonResponse({ ok: true }));

  await csrfFetchMiddleware('/api/session/guest', { method: 'POST' });

  const request = fetchMock.mock.calls[1];
  const init = request?.[1];
  expect(new Headers(init?.headers).get('X-CSRF-TOKEN')).toBe('csrf-one');
  expect(init?.credentials).toBe('same-origin');
});

test('refreshes once and retries an antiforgery failure', async () => {
  const fetchMock = vi
    .spyOn(globalThis, 'fetch')
    .mockResolvedValueOnce(jsonResponse({ token: 'csrf-old' }))
    .mockResolvedValueOnce(
      jsonResponse(
        {
          type: 'https://movestack.local/problems/antiforgery',
          title: 'Antiforgery validation failed.',
          status: 400,
        },
        400,
      ),
    )
    .mockResolvedValueOnce(jsonResponse({ token: 'csrf-new' }))
    .mockResolvedValueOnce(jsonResponse({ ok: true }));

  const response = await csrfFetchMiddleware('/api/projects', { method: 'POST' });

  expect(response.ok).toBe(true);
  expect(fetchMock).toHaveBeenCalledTimes(4);
  const retry = fetchMock.mock.calls[3];
  expect(new Headers(retry?.[1]?.headers).get('X-CSRF-TOKEN')).toBe('csrf-new');
});
