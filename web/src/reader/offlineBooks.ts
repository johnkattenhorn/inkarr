export const OFFLINE_BOOKS_CACHE_NAME = 'inkarr-offline-books-v1';

export type ReaderTheme = 'light' | 'sepia' | 'dark';

export type ReaderPreferences = {
  readonly theme: ReaderTheme;
  readonly fontSize: number;
  readonly lineHeight: number;
};

export type LocalReadingProgress = {
  readonly bookKey: string;
  readonly bookRef: string;
  readonly title: string;
  readonly primaryAuthor: string;
  readonly coverImage: string | null;
  readonly cfi: string;
  readonly fraction: number;
  readonly chapterLabel: string | null;
  readonly updatedAt: string;
};

const PREFS_KEY = 'inkarr_reader_prefs_v1';
const PROGRESS_PREFIX = 'inkarr_reader_progress_v1:';

export const DEFAULT_READER_PREFS: ReaderPreferences = {
  theme: 'dark',
  fontSize: 105,
  lineHeight: 1.65,
};

function readerBookCacheKey(userId: string, bookRef: string): string {
  return `/offline-reader/${encodeURIComponent(userId)}/${encodeURIComponent(bookRef)}`;
}

function progressStorageKey(userId: string, bookKey: string): string {
  return `${PROGRESS_PREFIX}${encodeURIComponent(userId)}:${bookKey}`;
}

export function supportsOfflineCache(): boolean {
  return typeof caches !== 'undefined' && typeof caches.open === 'function';
}

export async function isBookSavedOffline(userId: string, bookRef: string): Promise<boolean> {
  if (!supportsOfflineCache() || !userId) {
    return false;
  }
  try {
    const cache = await caches.open(OFFLINE_BOOKS_CACHE_NAME);
    const match = await cache.match(readerBookCacheKey(userId, bookRef));
    return Boolean(match);
  } catch {
    return false;
  }
}

export async function getOfflineBookBlob(userId: string, bookRef: string): Promise<Blob | null> {
  if (!supportsOfflineCache() || !userId) {
    return null;
  }
  try {
    const cache = await caches.open(OFFLINE_BOOKS_CACHE_NAME);
    const match = await cache.match(readerBookCacheKey(userId, bookRef));
    return match ? await match.blob() : null;
  } catch {
    return null;
  }
}

export async function saveBookOffline(
  userId: string,
  bookRef: string,
  blob: Blob,
): Promise<boolean> {
  if (!supportsOfflineCache() || !userId) {
    return false;
  }
  try {
    const cache = await caches.open(OFFLINE_BOOKS_CACHE_NAME);
    const response = new Response(blob, {
      status: 200,
      headers: {
        'Content-Type': blob.type || 'application/epub+zip',
      },
    });
    await cache.put(readerBookCacheKey(userId, bookRef), response);
    return true;
  } catch {
    return false;
  }
}

export async function removeOfflineBook(userId: string, bookRef: string): Promise<boolean> {
  if (!supportsOfflineCache() || !userId) {
    return false;
  }
  try {
    const cache = await caches.open(OFFLINE_BOOKS_CACHE_NAME);
    return await cache.delete(readerBookCacheKey(userId, bookRef));
  } catch {
    return false;
  }
}

export async function clearAllOfflineReaderData(): Promise<void> {
  try {
    if (typeof caches !== 'undefined' && typeof caches.delete === 'function') {
      await caches.delete(OFFLINE_BOOKS_CACHE_NAME);
    }
  } catch {
    // Ignore storage failures in restricted contexts.
  }

  try {
    if (typeof localStorage !== 'undefined' && typeof localStorage.length === 'number') {
      const toRemove: string[] = [];
      for (let i = 0; i < localStorage.length; i++) {
        const key = localStorage.key(i);
        if (key?.startsWith(PROGRESS_PREFIX)) {
          toRemove.push(key);
        }
      }
      for (const key of toRemove) {
        localStorage.removeItem(key);
      }
    }
  } catch {
    // Ignore storage failures in private browsing.
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function isValidTheme(value: unknown): value is ReaderTheme {
  return value === 'light' || value === 'sepia' || value === 'dark';
}

export function loadReaderPrefs(): ReaderPreferences {
  try {
    const raw = localStorage.getItem(PREFS_KEY);
    if (!raw) {
      return DEFAULT_READER_PREFS;
    }
    const parsed: unknown = JSON.parse(raw);
    if (!isRecord(parsed)) {
      return DEFAULT_READER_PREFS;
    }
    const theme = isValidTheme(parsed['theme']) ? parsed['theme'] : DEFAULT_READER_PREFS.theme;
    const rawSize =
      typeof parsed['fontSize'] === 'number' ? parsed['fontSize'] : DEFAULT_READER_PREFS.fontSize;
    const rawLine =
      typeof parsed['lineHeight'] === 'number'
        ? parsed['lineHeight']
        : DEFAULT_READER_PREFS.lineHeight;
    return {
      theme,
      fontSize: Math.min(150, Math.max(85, Math.round(rawSize))),
      lineHeight: Math.min(2.0, Math.max(1.3, Number(rawLine.toFixed(2)))),
    };
  } catch {
    return DEFAULT_READER_PREFS;
  }
}

export function saveReaderPrefs(prefs: ReaderPreferences): void {
  try {
    localStorage.setItem(PREFS_KEY, JSON.stringify(prefs));
  } catch {
    // Ignore storage quota or private-mode errors.
  }
}

export function loadLocalProgress(userId: string, bookKey: string): LocalReadingProgress | null {
  if (!userId) {
    return null;
  }
  try {
    const raw = localStorage.getItem(progressStorageKey(userId, bookKey));
    if (!raw) {
      return null;
    }
    const parsed: unknown = JSON.parse(raw);
    if (!isRecord(parsed)) {
      return null;
    }
    if (
      typeof parsed['bookKey'] !== 'string' ||
      typeof parsed['bookRef'] !== 'string' ||
      typeof parsed['cfi'] !== 'string' ||
      typeof parsed['fraction'] !== 'number' ||
      typeof parsed['updatedAt'] !== 'string'
    ) {
      return null;
    }
    return {
      bookKey: parsed['bookKey'],
      bookRef: parsed['bookRef'],
      title: typeof parsed['title'] === 'string' ? parsed['title'] : 'Untitled',
      primaryAuthor: typeof parsed['primaryAuthor'] === 'string' ? parsed['primaryAuthor'] : '',
      coverImage: typeof parsed['coverImage'] === 'string' ? parsed['coverImage'] : null,
      cfi: parsed['cfi'],
      fraction: parsed['fraction'],
      chapterLabel: typeof parsed['chapterLabel'] === 'string' ? parsed['chapterLabel'] : null,
      updatedAt: parsed['updatedAt'],
    };
  } catch {
    return null;
  }
}

export function saveLocalProgress(userId: string, progress: LocalReadingProgress): void {
  if (!userId) {
    return;
  }
  try {
    localStorage.setItem(progressStorageKey(userId, progress.bookKey), JSON.stringify(progress));
  } catch {
    // Ignore storage quota or private-mode errors.
  }
}
