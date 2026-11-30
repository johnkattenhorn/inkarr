import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App.tsx';
import { server } from './test/setup.ts';

function renderWithQuery(ui: React.ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
}

const ownerUser = {
  id: '0195f7a0-0000-7000-8000-000000000001',
  username: 'john',
  email: 'john@example.com',
  role: 'Owner',
  isAdmin: true,
  canRequest: true,
  autoApprove: true,
  manageRequests: true,
  preferredFormat: 'Epub',
  isDisabled: false,
  createdAt: '2026-11-29T12:00:00Z',
  lastLoginAt: '2026-11-29T12:05:00Z',
};

describe('Universal owned-book download and mobile Share Sheet', () => {
  afterEach(() => {
    window.location.hash = '';
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, 'share');
    Reflect.deleteProperty(navigator, 'canShare');
  });

  it('shows Download EPUB and hands off file via Web Share API even when requestId is null', async () => {
    window.location.hash = '#/book/hc%3A42';
    const shareMock = vi.fn<(data?: ShareData) => Promise<void>>().mockResolvedValue(undefined);
    const canShareMock = vi.fn<(data?: ShareData) => boolean>().mockReturnValue(true);
    Object.defineProperty(navigator, 'share', { value: shareMock, configurable: true });
    Object.defineProperty(navigator, 'canShare', { value: canShareMock, configurable: true });

    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 0,
          user: ownerUser,
          sso: null,
        }),
      ),
      http.get('*/api/profile', () =>
        HttpResponse.json({
          username: 'john',
          preferredFormat: 'Epub',
          hasOpdsToken: false,
          opdsTokenCreatedAt: null,
          kindleEmail: null,
          autoSendToKindle: false,
          smtpEnabled: false,
          smtpFromAddress: '',
        }),
      ),
      http.get('*/api/catalog/books/*/audiobook', () =>
        HttpResponse.json({
          enabled: false,
          state: 'disabled',
          canRequest: false,
          match: null,
          searchLink: null,
          errorMessage: null,
        }),
      ),
      http.get(
        '*/api/catalog/books/*/download',
        () =>
          new HttpResponse(new Uint8Array([80, 75, 3, 4]), {
            status: 200,
            headers: {
              'Content-Type': 'application/epub+zip',
              'Content-Disposition': 'attachment; filename="Dune - Frank Herbert.epub"',
            },
          }),
      ),
      http.get('*/api/catalog/books/*', () =>
        HttpResponse.json({
          book: {
            ref: 'hc:42',
            title: 'Dune',
            subtitle: null,
            authors: ['Frank Herbert'],
            series: [],
            isbn13: '9780441172719',
            isbn10: null,
            pages: 688,
            releaseDate: '1965-08-01',
            language: 'en',
            publisher: 'Chilton',
            description: 'Classic sci-fi.',
            genres: ['Science Fiction'],
            coverUrl: null,
            coverSmallUrl: null,
            rating: 4.8,
            sourceUrl: null,
            provider: 'Hardcover',
            status: {
              state: 'Available',
              requestId: null,
              progress: 100,
              readLink: null,
              canDownload: true,
              libraryProvider: 'LocalFolder',
              downloadFormat: 'EPUB',
            },
          },
        }),
      ),
    );

    renderWithQuery(<App />);

    const downloadLink = await screen.findByRole('link', { name: /Download EPUB/i });
    expect(downloadLink).toHaveAttribute('href', '/api/catalog/books/hc%3A42/download');

    const shareButton = screen.getByRole('button', { name: /Open in Reader App/i });
    fireEvent.click(shareButton);

    await waitFor(() => {
      expect(shareMock).toHaveBeenCalledTimes(1);
    });

    const firstCall = shareMock.mock.calls[0]?.[0];
    expect(firstCall?.title).toBe('Dune');
    expect(firstCall?.files?.[0]?.name).toBe('Dune - Frank Herbert.epub');
    expect(firstCall?.files?.[0]?.type).toBe('application/epub+zip');
  });
});
