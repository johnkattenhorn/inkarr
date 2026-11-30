import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { http, HttpResponse } from 'msw';
import { server } from './test/setup.ts';
import {
  attachEpubSanitizer,
  isSafeExternalHref,
  sanitizeEpubCss,
  sanitizeEpubMarkup,
} from './reader/sanitizeEpub.ts';
import {
  clearAllOfflineReaderData,
  getOfflineBookBlob,
  isBookSavedOffline,
  loadLocalProgress,
  loadReaderPrefs,
  removeOfflineBook,
  saveBookOffline,
  saveLocalProgress,
  saveReaderPrefs,
} from './reader/offlineBooks.ts';
import { DiscoverPage } from './pages/DiscoverPage.tsx';
import { BookDetailPage } from './pages/BookDetailPage.tsx';
import type { UserSummary } from './api/client.ts';
import type { FoliateReaderHandle, ReaderLocationUpdate } from './reader/foliateHost.ts';

let capturedOnRelocate: ((loc: ReaderLocationUpdate) => void) | null = null;
const mockReaderHandle: FoliateReaderHandle = {
  toc: [
    { label: 'Chapter 1: Arrakis', href: 'ch1.xhtml' },
    { label: 'Chapter 2: Muad’Dib', href: 'ch2.xhtml' },
  ],
  bookTitle: 'Dune',
  next: vi.fn(() => Promise.resolve()),
  prev: vi.fn(() => Promise.resolve()),
  goTo: vi.fn(() => Promise.resolve()),
  applyPrefs: vi.fn(),
  destroy: vi.fn(),
};

vi.mock('./reader/foliateHost.ts', () => ({
  mountFoliateReader: vi.fn(
    (
      _container: HTMLElement,
      _blob: Blob,
      _initialCfi: string | null,
      _prefs: unknown,
      onRelocate: (loc: ReaderLocationUpdate) => void,
    ) => {
      capturedOnRelocate = onRelocate;
      return Promise.resolve(mockReaderHandle);
    },
  ),
}));

import { ReaderPage } from './pages/ReaderPage.tsx';

function renderWithQuery(ui: React.ReactElement) {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(<QueryClientProvider client={client}>{ui}</QueryClientProvider>);
}

const sampleUser: UserSummary = {
  id: '00000000-0000-0000-0000-000000000001',
  username: 'alice',
  email: 'alice@example.com',
  role: 'User',
  isAdmin: false,
  canRequest: true,
  autoApprove: true,
  manageRequests: false,
  preferredFormat: 'Epub',
  isDisabled: false,
  createdAt: '2026-11-30T00:00:00Z',
  lastLoginAt: null,
};

function installMemoryStorage() {
  const data = new Map<string, string>();
  vi.stubGlobal('localStorage', {
    get length() {
      return data.size;
    },
    key: (idx: number) => Array.from(data.keys())[idx] ?? null,
    getItem: (key: string) => data.get(key) ?? null,
    setItem: (key: string, value: string) => {
      data.set(key, value);
    },
    removeItem: (key: string) => {
      data.delete(key);
    },
    clear: () => {
      data.clear();
    },
  });
}

describe('EPUB sanitizer and offline storage helpers', () => {
  beforeEach(() => {
    installMemoryStorage();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('strips scripts, XSLT PIs, custom XML ns hrefs, SMIL, beacons, and unsafe CSS from EPUBs', () => {
    const hostile = [
      '<?xml-stylesheet type="text/xsl" href="evil.xsl"?>',
      '<html xmlns="http://www.w3.org/1999/xhtml" xmlns:x="http://www.w3.org/1999/xlink"><head>',
      '<meta http-equiv="refresh" content="0;url=https://evil.example"/>',
      '<style>@import url("https://evil.example/a.css"); body { background: url("https://evil.example/b.png"); }</style>',
      '<script>window.__pwned = true;</script>',
      '</head><body onload="alert(1)">',
      '<h1>Chapter 1</h1>',
      '<p onclick="evil()" style="background: url(/api/auth/oidc/start)">Safe paragraph</p>',
      '<a href="javascript:alert(2)">Bad link</a>',
      '<a href="https://example.com/notes">Good link</a>',
      '<img src="https://attacker.example/beacon.png" onerror="alert(3)"/>',
      '<img src="blob:https://inkarr.local/123" alt="internal"/>',
      '<svg><a x:href="javascript:alert(4)"><animate attributeName="href" to="javascript:alert(5)"/></a><foreignObject><p>bad</p></foreignObject></svg>',
      '<iframe src="https://evil.example"></iframe>',
      '</body></html>',
    ].join('');

    const clean = sanitizeEpubMarkup(hostile, 'application/xhtml+xml');
    expect(clean).toContain('Chapter 1');
    expect(clean).toContain('Safe paragraph');
    expect(clean).toContain('https://example.com/notes');
    expect(clean).toContain('blob:https://inkarr.local/123');
    expect(clean).not.toContain('xml-stylesheet');
    expect(clean).not.toContain('<script');
    expect(clean).not.toContain('<iframe');
    expect(clean).not.toContain('foreignObject');
    expect(clean).not.toContain('<animate');
    expect(clean).not.toContain('onload');
    expect(clean).not.toContain('onclick');
    expect(clean).not.toContain('onerror');
    expect(clean).not.toContain('javascript:');
    expect(clean).not.toContain('attacker.example');
    expect(clean).not.toContain('/api/auth/oidc/start');
    expect(clean).not.toContain('@import');
    expect(clean).not.toContain('refresh');

    expect(
      sanitizeEpubCss(
        '@import "https://evil.test/x.css"; a { background: url(https://evil.test/p.png); }',
      ),
    ).not.toContain('evil.test');
    expect(() => attachEpubSanitizer({})).toThrow();
    expect(isSafeExternalHref('https://example.com')).toBe(true);
    expect(isSafeExternalHref('javascript:alert(1)')).toBe(false);
    expect(isSafeExternalHref('data:text/html,hi')).toBe(false);
  });

  it('scopes local progress and offline cache per user and clears them on sign-out', async () => {
    saveReaderPrefs({ theme: 'sepia', fontSize: 120, lineHeight: 1.8 });
    expect(loadReaderPrefs()).toEqual({ theme: 'sepia', fontSize: 120, lineHeight: 1.8 });

    saveLocalProgress('user-a', {
      bookKey: 'ol:OL2W',
      bookRef: 'ol:OL2W',
      title: 'Dune',
      primaryAuthor: 'Frank Herbert',
      coverImage: null,
      cfi: 'epubcfi(/6/4!/4/2)',
      fraction: 0.42,
      chapterLabel: 'Chapter 2',
      updatedAt: '2026-11-30T09:00:00Z',
    });
    expect(loadLocalProgress('user-a', 'ol:OL2W')?.cfi).toBe('epubcfi(/6/4!/4/2)');
    expect(loadLocalProgress('user-b', 'ol:OL2W')).toBeNull();

    const store = new Map<string, Response>();
    let deletedCache = false;
    const fakeCache = {
      match: (key: string) => Promise.resolve(store.get(key)),
      put: (key: string, res: Response) => {
        store.set(key, res);
        return Promise.resolve();
      },
      delete: (key: string) => Promise.resolve(store.delete(key)),
    };
    vi.stubGlobal('caches', {
      open: () => Promise.resolve(fakeCache),
      delete: () => {
        deletedCache = true;
        store.clear();
        return Promise.resolve(true);
      },
    });

    expect(await isBookSavedOffline('user-a', 'ol:OL2W')).toBe(false);
    expect(await saveBookOffline('user-a', 'ol:OL2W', new Blob(['PK\u0003\u0004epub']))).toBe(true);
    expect(await isBookSavedOffline('user-a', 'ol:OL2W')).toBe(true);
    expect(await isBookSavedOffline('user-b', 'ol:OL2W')).toBe(false);
    expect(await getOfflineBookBlob('user-a', 'ol:OL2W')).not.toBeNull();
    expect(await getOfflineBookBlob('user-b', 'ol:OL2W')).toBeNull();

    await clearAllOfflineReaderData();
    expect(deletedCache).toBe(true);
    expect(loadLocalProgress('user-a', 'ol:OL2W')).toBeNull();
    expect(await removeOfflineBook('user-a', 'ol:OL2W')).toBe(false);
  });
});

describe('ReaderPage controls and progress sync', () => {
  beforeEach(() => {
    installMemoryStorage();
    capturedOnRelocate = null;
    vi.clearAllMocks();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('renders ReaderPage controls, TOC drawer, theme preferences, and syncs progress', async () => {
    let savedCfi: string | null = null;

    server.use(
      http.get('/api/catalog/books/:bookRef', () =>
        HttpResponse.json({
          book: {
            ref: 'ol:OL2W',
            provider: 'OpenLibrary',
            title: 'Dune',
            subtitle: null,
            authors: ['Frank Herbert'],
            series: [],
            isbn10: null,
            isbn13: '9780441172719',
            description: 'Desert planet.',
            pages: 688,
            language: 'en',
            releaseDate: '1965',
            publisher: 'Chilton',
            coverUrl: null,
            coverSmallUrl: null,
            rating: 4.5,
            genres: ['Sci-Fi'],
            sourceUrl: null,
            status: null,
          },
        }),
      ),
      http.get('/api/reader/progress/:bookKey', () =>
        HttpResponse.json({ title: 'reader.progress_not_found' }, { status: 404 }),
      ),
      http.get(
        '/api/reader/books/:bookRef/file',
        () =>
          new HttpResponse(new Uint8Array([0x50, 0x4b, 0x03, 0x04, 0x00]), {
            status: 200,
            headers: { 'Content-Type': 'application/epub+zip' },
          }),
      ),
      http.put('/api/reader/progress/:bookKey', async ({ request }) => {
        const parsed: unknown = await request.json();
        if (
          typeof parsed === 'object' &&
          parsed !== null &&
          'cfi' in parsed &&
          typeof parsed.cfi === 'string'
        ) {
          savedCfi = parsed.cfi;
        }
        return HttpResponse.json({
          progress: {
            bookKey: 'ol:OL2W',
            bookRef: 'ol:OL2W',
            title: 'Dune',
            primaryAuthor: 'Frank Herbert',
            coverImage: null,
            cfi: 'epubcfi(/6/4!/4/2)',
            fraction: 0.45,
            chapterLabel: 'Chapter 1: Arrakis',
            updatedAt: '2026-11-30T09:10:00Z',
          },
        });
      }),
    );

    const { unmount } = renderWithQuery(<ReaderPage bookRef="ol:OL2W" userId={sampleUser.id} />);

    expect(await screen.findByText('Dune')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Contents' }));
    fireEvent.click(screen.getByRole('button', { name: 'Chapter 2: Muad’Dib' }));
    expect(mockReaderHandle.goTo).toHaveBeenCalledWith('ch2.xhtml');

    fireEvent.click(screen.getByRole('button', { name: 'Appearance' }));
    fireEvent.click(screen.getByRole('button', { name: 'Sepia' }));
    expect(mockReaderHandle.applyPrefs).toHaveBeenCalledWith(
      expect.objectContaining({ theme: 'sepia' }),
    );

    capturedOnRelocate?.({
      cfi: 'epubcfi(/6/4!/4/2)',
      fraction: 0.45,
      chapterLabel: 'Chapter 1: Arrakis',
    });
    expect(await screen.findByText('45%')).toBeInTheDocument();

    unmount();
    await waitFor(() => {
      expect(savedCfi).toBe('epubcfi(/6/4!/4/2)');
    });
  });
});

describe('Discover Continue Reading and BookDetail Read in Inkarr', () => {
  it('shows Continue Reading row on DiscoverPage and Read in Inkarr on BookDetailPage for EPUBs', async () => {
    server.use(
      http.get('/api/catalog/discover', () =>
        HttpResponse.json({ primaryProvider: 'OpenLibrary', rows: [] }),
      ),
      http.get('/api/reader/progress', () =>
        HttpResponse.json({
          items: [
            {
              bookKey: 'ol:OL2W',
              bookRef: 'ol:OL2W',
              title: 'Dune',
              primaryAuthor: 'Frank Herbert',
              coverImage: null,
              cfi: 'epubcfi(/6/4!/4/2)',
              fraction: 0.62,
              chapterLabel: 'Chapter 4',
              updatedAt: '2026-11-30T09:00:00Z',
            },
          ],
        }),
      ),
      http.get('/api/catalog/books/:bookRef', () =>
        HttpResponse.json({
          book: {
            ref: 'ol:OL2W',
            provider: 'OpenLibrary',
            title: 'Dune',
            subtitle: null,
            authors: ['Frank Herbert'],
            series: [],
            isbn10: null,
            isbn13: '9780441172719',
            description: 'Desert planet.',
            pages: 688,
            language: 'en',
            releaseDate: '1965',
            publisher: 'Chilton',
            coverUrl: null,
            coverSmallUrl: null,
            rating: 4.5,
            genres: ['Sci-Fi'],
            sourceUrl: null,
            status: {
              state: 'Available',
              requestId: null,
              progress: 100,
              readLink: null,
              libraryProvider: 'LocalFolder',
              canDownload: true,
              downloadFormat: 'EPUB',
            },
          },
        }),
      ),
      http.get('/api/profile', () =>
        HttpResponse.json({
          preferredFormat: 'Epub',
          hasOpdsToken: false,
          opdsTokenCreatedAt: null,
          opdsFeedPath: '/opds',
          kindleEmail: null,
          autoSendToKindle: false,
          smtpEnabled: false,
          smtpFromAddress: null,
        }),
      ),
      http.get('/api/catalog/books/:bookRef/audiobook', () =>
        HttpResponse.json({ enabled: false, available: false, status: 'Disabled' }),
      ),
    );

    renderWithQuery(<DiscoverPage />);
    expect(await screen.findByText('Continue Reading')).toBeInTheDocument();
    expect(screen.getByText('62%')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Dune/i })).toHaveAttribute('href', '#/read/ol%3AOL2W');

    renderWithQuery(<BookDetailPage bookRef="ol:OL2W" user={sampleUser} />);
    const readLink = await screen.findByRole('link', { name: 'Read in Inkarr' });
    expect(readLink).toHaveAttribute('href', '#/read/ol%3AOL2W');
  });
});
