import createClient from 'openapi-fetch';
import type { components, paths } from './schema.d.ts';

export type SystemStatus = components['schemas']['GetSystemStatusResponse'];
export type UserSummary = components['schemas']['UserSummary'];
export type UserRow = components['schemas']['ListUsersUserRow'];
export type InviteRow = components['schemas']['ListInvitesInviteRow'];
export type CreatedInvite = components['schemas']['CreateInviteResponse'];
export type InviteInfo = components['schemas']['GetInviteInfoResponse'];
export type OidcSettings = components['schemas']['GetOidcSettingsResponse'];
export type UserRole = components['schemas']['UserRole'];

export type ApiError = {
  readonly kind: 'network' | 'http';
  readonly status?: number;
  readonly code?: string;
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

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function readProblemMessage(error: unknown, status: number): ApiError {
  if (isRecord(error)) {
    const detail = typeof error['detail'] === 'string' ? error['detail'] : undefined;
    const title = typeof error['title'] === 'string' ? error['title'] : undefined;
    const errors = error['errors'];
    if (isRecord(errors)) {
      const firstList = Object.values(errors)[0];
      if (Array.isArray(firstList) && typeof firstList[0] === 'string') {
        return { kind: 'http', status, code: title, message: firstList[0] };
      }
    }
    if (detail) {
      return { kind: 'http', status, code: title, message: detail };
    }
    if (title) {
      return { kind: 'http', status, code: title, message: title };
    }
  }
  return {
    kind: 'http',
    status,
    message: `Request failed with status ${String(status)}`,
  };
}

async function unwrap<T>(
  call: () => Promise<{ data?: T; error?: unknown; response: Response }>,
): Promise<Result<T>> {
  try {
    const { data, error, response } = await call();
    if (!response.ok || data === undefined) {
      return { ok: false, error: readProblemMessage(error, response.status) };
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

export const fetchSystemStatus = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/status', { signal }));

export const setupOwner = (body: components['schemas']['SetupOwnerRequest']) =>
  unwrap(() => apiClient.POST('/api/auth/setup', { body }));

export const loginWithPassword = (body: components['schemas']['AuthEndpointsLoginBody']) =>
  unwrap(() => apiClient.POST('/api/auth/login', { body }));

export const logoutSession = () => unwrap(() => apiClient.POST('/api/auth/logout'));

export const fetchUsers = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/users', { signal }));

export const updateUserAccess = (
  id: string,
  body: components['schemas']['UserEndpointsUpdateAccessBody'],
) => unwrap(() => apiClient.PUT('/api/users/{id}', { params: { path: { id } }, body }));

export const deleteUser = (id: string) =>
  unwrap(() => apiClient.DELETE('/api/users/{id}', { params: { path: { id } } }));

export const fetchInvites = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/invites', { signal }));

export const createInvite = (body: components['schemas']['InviteEndpointsCreateInviteBody']) =>
  unwrap(() => apiClient.POST('/api/invites', { body }));

export const revokeInvite = (id: string) =>
  unwrap(() => apiClient.DELETE('/api/invites/{id}', { params: { path: { id } } }));

export const fetchInviteInfo = (token: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/invites/public/{token}', { params: { path: { token } }, signal }),
  );

export const redeemInvite = (
  token: string,
  body: components['schemas']['InviteEndpointsRedeemInviteBody'],
) =>
  unwrap(() =>
    apiClient.POST('/api/invites/public/{token}/redeem', { params: { path: { token } }, body }),
  );

export const fetchOidcSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/oidc', { signal }));

export const updateOidcSettings = (body: components['schemas']['UpdateOidcSettingsRequest']) =>
  unwrap(() => apiClient.PUT('/api/settings/oidc', { body }));

export const testOidcSettings = (issuer: string) =>
  unwrap(() => apiClient.POST('/api/settings/oidc/test', { body: { issuer } }));
