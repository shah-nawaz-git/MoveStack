import createClient from 'openapi-fetch';
import type { paths } from './schema';
import { isProblem } from './problem';

let csrfToken: string | undefined;

export async function refreshCsrfToken(): Promise<string> {
  const response = await globalThis.fetch('/api/antiforgery/token', {
    credentials: 'same-origin',
  });
  if (!response.ok) {
    throw new Error('Unable to obtain an antiforgery token.');
  }

  const body = (await response.json()) as { token: string };
  csrfToken = body.token;
  return body.token;
}

export function clearCsrfToken(): void {
  csrfToken = undefined;
}

export const csrfFetchMiddleware: typeof fetch = async (input, init) => {
  const method = (init?.method ?? (input instanceof Request ? input.method : 'GET')).toUpperCase();
  const unsafe = !['GET', 'HEAD', 'OPTIONS', 'TRACE'].includes(method);
  const headers = new Headers(
    init?.headers ?? (input instanceof Request ? input.headers : undefined),
  );

  if (unsafe) {
    headers.set('X-CSRF-TOKEN', csrfToken ?? (await refreshCsrfToken()));
  }

  const requestInit: RequestInit = {
    ...init,
    method,
    headers,
    credentials: 'same-origin',
  };
  let response = await globalThis.fetch(input, requestInit);
  if (!unsafe || response.status !== 400) {
    return response;
  }

  const body = (await response
    .clone()
    .json()
    .catch(() => null)) as unknown;
  if (!isProblem(body) || !body.type.endsWith('/antiforgery')) {
    return response;
  }

  headers.set('X-CSRF-TOKEN', await refreshCsrfToken());
  response = await globalThis.fetch(input, { ...requestInit, headers });
  return response;
};

export const apiClient = createClient<paths>({
  credentials: 'same-origin',
  fetch: csrfFetchMiddleware,
});
