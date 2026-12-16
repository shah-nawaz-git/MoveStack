import type { paths } from './schema';
import { csrfFetchMiddleware } from './client';
import { isProblem, type ProblemDetails } from './problem';

/** A route template that exists in the generated OpenAPI contract (compile-time drift check). */
export type ApiPath = keyof paths;

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly problem: ProblemDetails | null,
  ) {
    super(problem?.title ?? `Request failed with status ${status}`);
    this.name = 'ApiError';
  }

  /** Field-keyed validation messages (400/422) when present. */
  get fieldErrors(): Record<string, string[]> {
    return this.problem?.errors ?? {};
  }
}

export class ConflictError extends ApiError {
  constructor(
    problem: ProblemDetails,
    public readonly currentVersion: number,
  ) {
    super(409, problem);
    this.name = 'ConflictError';
  }
}

export function isConflict(error: unknown): error is ConflictError {
  return error instanceof ConflictError;
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError;
}

export function describeError(error: unknown): string {
  if (error instanceof ApiError) {
    const fields = Object.values(error.fieldErrors).flat();
    if (fields.length > 0) return fields[0] ?? error.message;
    return error.problem?.detail ?? error.message;
  }
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}

/** Fills `{id}`-style parameters of a contract path. */
export function route<P extends ApiPath>(path: P, params: Record<string, string> = {}): string {
  return path.replace(/\{(\w+)\}/g, (_, key: string) => {
    const value = params[key];
    if (value === undefined) throw new Error(`Missing route parameter "${key}" for ${path}`);
    return encodeURIComponent(value);
  });
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  query?: Record<string, string | number | undefined>;
  signal?: AbortSignal;
}

export async function request<T>(url: string, options: RequestOptions = {}): Promise<T> {
  const search = options.query
    ? '?' +
      Object.entries(options.query)
        .filter(([, value]) => value !== undefined)
        .map(([key, value]) => `${encodeURIComponent(key)}=${encodeURIComponent(String(value))}`)
        .join('&')
    : '';
  const init: RequestInit = { method: options.method ?? 'GET' };
  if (options.signal) init.signal = options.signal;
  if (options.body !== undefined) {
    init.headers = { 'Content-Type': 'application/json' };
    init.body = JSON.stringify(options.body);
  }
  const response = await csrfFetchMiddleware(url + search, init);
  if (response.ok) {
    if (response.status === 204) return undefined as T;
    const text = await response.text();
    return (text.length === 0 ? undefined : JSON.parse(text)) as T;
  }
  const body: unknown = await response
    .clone()
    .json()
    .catch(() => null);
  const problem = isProblem(body) ? body : null;
  if (response.status === 409 && problem) {
    throw new ConflictError(problem, Number(problem['currentVersion'] ?? 0));
  }
  throw new ApiError(response.status, problem);
}
