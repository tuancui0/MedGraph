import createClient from 'openapi-fetch';
import { useAuth } from '../lib/auth';
import type { paths } from './schema';
import type { Session } from './types';

/** A failed request, carrying the server's problem details. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fields: Record<string, string[]> = {},
    readonly traceId?: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }

  static from(status: number, body: unknown): ApiError {
    const problem = (typeof body === 'object' && body !== null ? body : {}) as {
      title?: string;
      code?: string;
      errors?: Record<string, string[]>;
      traceId?: string;
    };
    const fallback = status >= 500 ? 'The server could not complete the request.' : 'The request failed.';
    return new ApiError(status, problem.code ?? 'error', problem.title ?? fallback, problem.errors ?? {}, problem.traceId);
  }
}

const origin = () => window.location.origin;

async function requestSession(): Promise<Session | null> {
  const response = await fetch(`${origin()}/api/v1/auth/refresh`, {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'X-MedGraph-Client': 'web' },
  });
  if (response.status === 401) return null;
  if (!response.ok) throw ApiError.from(response.status, await response.json().catch(() => null));
  return (await response.json()) as Session;
}

let refreshing: Promise<Session | null> | null = null;

/**
 * Exchanges the refresh cookie for a new session. A refresh token works once, so calls are serialised within
 * this tab and, where the browser supports locks, across tabs.
 */
export function refreshSession(): Promise<Session | null> {
  refreshing ??= (async () => {
    const run = async () => {
      const session = await requestSession();
      useAuth.getState().setSession(session);
      return session;
    };
    return navigator.locks ? navigator.locks.request('medgraph-refresh', run) : run();
  })().finally(() => {
    refreshing = null;
  });
  return refreshing;
}

/** Attaches the access token and retries once after renewing an expired one. */
async function authorizedFetch(request: Request): Promise<Response> {
  const token = useAuth.getState().session?.accessToken;
  const retry = request.clone();
  if (token) request.headers.set('Authorization', `Bearer ${token}`);
  const response = await fetch(request);
  if (response.status !== 401 || !token || new URL(request.url).pathname.startsWith('/api/v1/auth/')) return response;

  const session = await refreshSession();
  if (!session) return response;
  retry.headers.set('Authorization', `Bearer ${session.accessToken}`);
  return fetch(retry);
}

export const api = createClient<paths>({
  baseUrl: typeof window === 'undefined' ? '' : window.location.origin,
  fetch: authorizedFetch,
  // Repeated keys (?nodeTypes=a&nodeTypes=b) are what the API expects for lists.
  querySerializer: { array: { style: 'form', explode: true } },
});

type Result<T> = { data?: T; error?: unknown; response: Response };

/** Returns the body or throws an ApiError. */
export async function unwrap<T>(pending: Promise<Result<T>>): Promise<T> {
  const { data, error, response } = await pending;
  if (!response.ok) throw ApiError.from(response.status, error);
  return data as T;
}

export type Tagged<T> = { data: T; etag: string };

/** Like unwrap, also keeping the ETag needed to update the resource. */
export async function tagged<T>(pending: Promise<Result<T>>): Promise<Tagged<T>> {
  const { data, error, response } = await pending;
  if (!response.ok) throw ApiError.from(response.status, error);
  return { data: data as T, etag: response.headers.get('ETag') ?? '' };
}

export const ifMatch = (etag: string | number) => ({ 'If-Match': typeof etag === 'number' ? `"${etag}"` : etag });
