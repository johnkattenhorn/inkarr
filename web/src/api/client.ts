import createClient from 'openapi-fetch';
import type { components, paths } from './schema.d.ts';

export type SystemStatus = components['schemas']['GetSystemStatusResponse'];
export type UserSummary = components['schemas']['UserSummary'];
export type UserRow = components['schemas']['ListUsersUserRow'];
export type InviteRow = components['schemas']['ListInvitesInviteRow'];
export type CreatedInvite = components['schemas']['CreateInviteResponse'];
export type InviteInfo = components['schemas']['GetInviteInfoResponse'];
export type OidcSettings = components['schemas']['GetOidcSettingsResponse'];
export type CatalogSettings = components['schemas']['GetCatalogSettingsResponse'];
export type CatalogBook = components['schemas']['CatalogBookDto'];
export type DiscoverRow = components['schemas']['GetDiscoverRowsDiscoverRowDto'];
export type UserRole = components['schemas']['UserRole'];
export type EbookFormat = components['schemas']['EbookFormat'];
export type RequestDto = components['schemas']['RequestDto'];
export type ChaptarrSettings = components['schemas']['GetChaptarrSettingsResponse'];
export type ChaptarrTestResult = components['schemas']['ChaptarrTestResult'];
export type LibrarySettings = components['schemas']['GetLibrarySettingsResponse'];
export type LibraryTestResult = components['schemas']['LibraryTestResult'];
export type ScoredRelease = components['schemas']['ScoredRelease'];
export type IndexerSettings = components['schemas']['GetIndexerSettingsResponse'];
export type DownloadClientDto = components['schemas']['DownloadClientDto'];
export type FollowDto = components['schemas']['FollowDto'];
export type ReadingListEntryDto = components['schemas']['ReadingListEntryDto'];
export type NotificationSettings = components['schemas']['GetNotificationSettingsResponse'];
export type LogEntryDto = components['schemas']['LogEntryDto'];
export type SpokarrSettings = components['schemas']['GetSpokarrSettingsResponse'];
export type AudiobookStatus = components['schemas']['GetBookAudiobookStatusResponse'];
export type ReaderProfile = components['schemas']['GetMyReaderProfileResponse'];
export type SmtpSettings = components['schemas']['GetSmtpSettingsResponse'];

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

export const fetchCatalogSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/catalog', { signal }));

export const updateCatalogSettings = (
  body: components['schemas']['UpdateCatalogSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/catalog', { body }));

export const testHardcoverConnection = (token: string | null) =>
  unwrap(() => apiClient.POST('/api/settings/catalog/hardcover/test', { body: { token } }));

export const fetchDiscoverRows = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/catalog/discover', { signal }));

export const searchBooks = (q: string, genre: string | null, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/catalog/search', {
      params: { query: { q: q || undefined, genre: genre || undefined, limit: 36 } },
      signal,
    }),
  );

export const fetchBookList = (kind: string, name: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/catalog/list', {
      params: { query: { kind, name: name || undefined, limit: 40 } },
      signal,
    }),
  );

export const fetchBookDetail = (bookRef: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/catalog/books/{bookRef}', {
      params: { path: { bookRef } },
      signal,
    }),
  );

export const fetchRequests = (status: string | null, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/requests', {
      params: { query: { status: status || undefined } },
      signal,
    }),
  );

export const createBookRequest = (
  body: components['schemas']['RequestEndpointsCreateRequestBody'],
) => unwrap(() => apiClient.POST('/api/requests', { body }));

export const approveBookRequest = (id: string) =>
  unwrap(() => apiClient.POST('/api/requests/{id}/approve', { params: { path: { id } } }));

export const declineBookRequest = (id: string) =>
  unwrap(() => apiClient.POST('/api/requests/{id}/decline', { params: { path: { id } } }));

export const deleteBookRequest = (id: string) =>
  unwrap(() => apiClient.DELETE('/api/requests/{id}', { params: { path: { id } } }));

export const fetchChaptarrSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/chaptarr', { signal }));

export const updateChaptarrSettings = (
  body: components['schemas']['UpdateChaptarrSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/chaptarr', { body }));

export const testChaptarrConnection = (
  body: components['schemas']['TestChaptarrConnectionRequest'],
) => unwrap(() => apiClient.POST('/api/settings/chaptarr/test', { body }));

export const fetchLibrarySettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/library', { signal }));

export const updateLibrarySettings = (
  body: components['schemas']['UpdateLibrarySettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/library', { body }));

export const testLibraryConnection = (
  body: components['schemas']['TestLibraryConnectionRequest'],
) => unwrap(() => apiClient.POST('/api/settings/library/test', { body }));

export const createManualBookRequest = (
  body: components['schemas']['RequestEndpointsCreateManualRequestBody'],
) => unwrap(() => apiClient.POST('/api/requests/manual', { body }));

export const searchRequestReleases = (id: string, q?: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/requests/{id}/releases', {
      params: { path: { id }, query: { q: q || undefined } },
      signal,
    }),
  );

export const grabRelease = (
  id: string,
  body: components['schemas']['RequestEndpointsGrabReleaseBody'],
) => unwrap(() => apiClient.POST('/api/requests/{id}/grab', { params: { path: { id } }, body }));

export const fetchIndexerSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/indexers', { signal }));

export const updateIndexerSettings = (
  body: components['schemas']['UpdateIndexerSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/indexers', { body }));

export const testIndexerConnection = (
  body: components['schemas']['TestIndexerConnectionRequest'],
) => unwrap(() => apiClient.POST('/api/settings/indexers/test', { body }));

export const fetchDownloadClients = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/downloads', { signal }));

export const updateDownloadClient = (
  body: components['schemas']['UpdateDownloadClientSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/downloads', { body }));

export const testDownloadClient = (
  body: components['schemas']['TestDownloadClientConnectionRequest'],
) => unwrap(() => apiClient.POST('/api/settings/downloads/test', { body }));

export const fetchFollows = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/follows', { signal }));

export const createFollow = (body: components['schemas']['FollowEndpointsCreateFollowBody']) =>
  unwrap(() => apiClient.POST('/api/follows', { body }));

export const deleteFollow = (id: string) =>
  unwrap(() => apiClient.DELETE('/api/follows/{id}', { params: { path: { id } } }));

export const checkFollowsNow = () => unwrap(() => apiClient.POST('/api/follows/check'));

export const fetchReadingList = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/reading-list', { signal }));

export const importGoodreadsCsv = (
  body: components['schemas']['ReadingListEndpointsImportGoodreadsBody'],
) => unwrap(() => apiClient.POST('/api/reading-list/goodreads', { body }));

export const syncHardcoverWantToRead = (personalTokenOverride: string | null) =>
  unwrap(() =>
    apiClient.POST('/api/reading-list/hardcover/sync', { body: { personalTokenOverride } }),
  );

export const requestReadingListEntry = (id: string, preferredFormat: EbookFormat) =>
  unwrap(() =>
    apiClient.POST('/api/reading-list/{id}/request', {
      params: { path: { id } },
      body: { preferredFormat },
    }),
  );

export const deleteReadingListEntry = (id: string) =>
  unwrap(() => apiClient.DELETE('/api/reading-list/{id}', { params: { path: { id } } }));

export const fetchNotificationSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/notifications', { signal }));

export const updateNotificationSettings = (
  body: components['schemas']['UpdateNotificationSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/notifications', { body }));

export const testNotificationChannel = (
  body: components['schemas']['TestNotificationChannelRequest'],
) => unwrap(() => apiClient.POST('/api/settings/notifications/test', { body }));

export const fetchRecentLogs = (level: string | null, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/settings/logs', {
      params: { query: { level: level || undefined, limit: 200 } },
      signal,
    }),
  );

export const fetchSpokarrSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/spokarr', { signal }));

export const updateSpokarrSettings = (
  body: components['schemas']['UpdateSpokarrSettingsRequest'],
) => unwrap(() => apiClient.PUT('/api/settings/spokarr', { body }));

export const testSpokarrConnection = (
  body: components['schemas']['TestSpokarrConnectionRequest'],
) => unwrap(() => apiClient.POST('/api/settings/spokarr/test', { body }));

export const fetchBookAudiobookStatus = (bookRef: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/catalog/books/{bookRef}/audiobook', {
      params: { path: { bookRef } },
      signal,
    }),
  );

export const requestBookAudiobook = (bookRef: string, asin: string) =>
  unwrap(() =>
    apiClient.POST('/api/catalog/books/{bookRef}/audiobook/request', {
      params: { path: { bookRef } },
      body: { asin },
    }),
  );

export const fetchMyReaderProfile = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/profile', { signal }));

export const updateMyReaderProfile = (
  body: components['schemas']['ProfileEndpointsUpdateProfileBody'],
) => unwrap(() => apiClient.PUT('/api/profile', { body }));

export const rotateOpdsToken = () => unwrap(() => apiClient.POST('/api/profile/opds/rotate'));

export const revokeOpdsToken = () => unwrap(() => apiClient.DELETE('/api/profile/opds'));

export const fetchSmtpSettings = (signal?: AbortSignal) =>
  unwrap(() => apiClient.GET('/api/settings/smtp', { signal }));

export const updateSmtpSettings = (body: components['schemas']['UpdateSmtpSettingsRequest']) =>
  unwrap(() => apiClient.PUT('/api/settings/smtp', { body }));

export const testSmtpSettings = (body: components['schemas']['TestSmtpSettingsRequest']) =>
  unwrap(() => apiClient.POST('/api/settings/smtp/test', { body }));

export const sendBookToKindle = (bookRef: string) =>
  unwrap(() =>
    apiClient.POST('/api/catalog/books/{bookRef}/send-to-kindle', {
      params: { path: { bookRef } },
    }),
  );

export type ReadingProgressItem = components['schemas']['ReadingProgressDto'];

export const fetchReadingProgressList = (limit = 12, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/reader/progress', {
      params: { query: { limit } },
      signal,
    }),
  );

export const fetchReadingProgress = (bookKey: string, signal?: AbortSignal) =>
  unwrap(() =>
    apiClient.GET('/api/reader/progress/{bookKey}', {
      params: { path: { bookKey } },
      signal,
    }),
  );

export const saveReadingProgress = (
  bookKey: string,
  body: components['schemas']['ReaderEndpointsSaveProgressBody'],
) =>
  unwrap(() =>
    apiClient.PUT('/api/reader/progress/{bookKey}', {
      params: { path: { bookKey } },
      body,
    }),
  );
