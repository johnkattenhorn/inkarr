import createClient from 'openapi-fetch';
import type { components, paths } from './schema.d.ts';

export type SystemStatus = components['schemas']['GetSystemStatusResponse'];

export type ApiError = {
  readonly kind: 'network' | 'http';
  readonly status?: number;
  readonly message: string;
};

export type Result<T> =
  { readonly ok: true; readonly data: T } | { readonly ok: false; readonly error: ApiError };

const baseUrl =
  typeof window !== 'undefined' && window.location.origin !== 'null' ? window.location.origin : '';

export const apiClient = createClient<paths>({
  baseUrl,
  // Resolve globalThis.fetch per call so MSW intercepts requests in tests.
  fetch: (request) => globalThis.fetch(request),
});

export async function fetchSystemStatus(signal?: AbortSignal): Promise<Result<SystemStatus>> {
  try {
    const { data, response } = await apiClient.GET('/api/status', { signal });
    if (!response.ok || !data) {
      return {
        ok: false,
        error: {
          kind: 'http',
          status: response.status,
          message: `API responded with status ${String(response.status)}`,
        },
      };
    }
    return { ok: true, data };
  } catch (err) {
    return {
      ok: false,
      error: {
        kind: 'network',
        message: err instanceof Error ? err.message : 'Unable to reach Inkarr API',
      },
    };
  }
}
