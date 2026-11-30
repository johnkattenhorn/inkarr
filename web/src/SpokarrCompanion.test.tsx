import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it } from 'vitest';
import { App } from './App.tsx';
import { SpokarrSettingsPanel } from './pages/SpokarrSettingsPanel.tsx';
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

const sampleBook = {
  ref: 'hc:427798',
  title: "The Hitchhiker's Guide to the Galaxy",
  subtitle: null,
  authors: ['Douglas Adams'],
  series: [],
  isbn13: '9780345391803',
  isbn10: null,
  pages: 224,
  releaseDate: '1979-10-12',
  language: 'en',
  publisher: 'Pan Books',
  description: 'Sci-fi classic.',
  genres: ['Science Fiction'],
  coverUrl: null,
  coverSmallUrl: null,
  rating: 4.5,
  sourceUrl: null,
  provider: 'Hardcover',
  status: null,
};

describe('Spokarr Audiobook Companion', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('shows audiobook narrator/runtime and lets user request an audiobook via Spokarr', async () => {
    window.location.hash = '#/book/hc%3A427798';
    let requestedBody: unknown = null;
    let isRequested = false;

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
      http.get('*/api/catalog/books/*/audiobook', () =>
        HttpResponse.json({
          enabled: true,
          state: isRequested ? 'requested' : 'requestable',
          canRequest: !isRequested,
          match: {
            asin: 'B002V5D123',
            title: "The Hitchhiker's Guide to the Galaxy",
            authors: ['Douglas Adams'],
            narrators: ['Stephen Fry'],
            runtimeMinutes: 351,
            abridged: false,
            coverImage: null,
            progress: null,
            spokarrLink: 'https://spokarr.khn.family/#/book/B002V5D123',
            listenLink: null,
          },
          searchLink: 'https://spokarr.khn.family/#/search?q=Hitchhiker',
          errorMessage: null,
        }),
      ),
      http.get('*/api/catalog/books/*', () => HttpResponse.json({ book: sampleBook })),
      http.post('*/api/catalog/books/*/audiobook/request', async ({ request }) => {
        const body: unknown = await request.json();
        requestedBody = body;
        isRequested = true;
        return HttpResponse.json({
          requestId: 'req-ab-1',
          asin: 'B002V5D123',
          status: 'approved',
          spokarrLink: 'https://spokarr.khn.family/#/book/B002V5D123',
        });
      }),
    );

    renderWithQuery(<App />);

    expect(await screen.findByText(/Narrated by Stephen Fry/i)).toBeInTheDocument();
    expect(screen.getByText('5h 51m')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Request Audiobook/i }));

    expect(await screen.findByText(/Audiobook requested in Spokarr/i)).toBeInTheDocument();
    expect(requestedBody).toEqual({ asin: 'B002V5D123' });
  });

  it('shows Listen in Audiobookshelf when audiobook is already available', async () => {
    window.location.hash = '#/book/hc%3A427798';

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
      http.get('*/api/catalog/books/*/audiobook', () =>
        HttpResponse.json({
          enabled: true,
          state: 'available',
          canRequest: false,
          match: {
            asin: 'B002V5D123',
            title: "The Hitchhiker's Guide to the Galaxy",
            authors: ['Douglas Adams'],
            narrators: ['Stephen Fry'],
            runtimeMinutes: 351,
            abridged: false,
            coverImage: null,
            progress: null,
            spokarrLink: 'https://spokarr.khn.family/#/book/B002V5D123',
            listenLink: 'https://audiobookshelf.khn.family/item/abs-1',
          },
          searchLink: null,
          errorMessage: null,
        }),
      ),
      http.get('*/api/catalog/books/*', () => HttpResponse.json({ book: sampleBook })),
    );

    renderWithQuery(<App />);

    const listenLink = await screen.findByRole('link', { name: /Listen in Audiobookshelf/i });
    expect(listenLink).toHaveAttribute('href', 'https://audiobookshelf.khn.family/item/abs-1');
  });

  it('saves and tests Spokarr companion settings', async () => {
    server.use(
      http.get('*/api/settings/spokarr', () =>
        HttpResponse.json({
          enabled: false,
          serverAddress: '',
          publicAddress: '',
          username: '',
          hasPassword: false,
          allowMemberRequests: true,
        }),
      ),
      http.put('*/api/settings/spokarr', () =>
        HttpResponse.json({
          settings: {
            enabled: true,
            serverAddress: 'http://spokarr:5057',
            publicAddress: 'https://spokarr.khn.family',
            username: 'root',
            hasPassword: true,
            allowMemberRequests: true,
          },
        }),
      ),
      http.post('*/api/settings/spokarr/test', () =>
        HttpResponse.json({
          result: { version: '0.14.0', authenticatedUsername: 'root', role: 'admin' },
        }),
      ),
    );

    renderWithQuery(<SpokarrSettingsPanel />);

    const serverInput = await screen.findByLabelText(/Server URL/i);
    fireEvent.change(serverInput, { target: { value: 'http://spokarr:5057' } });
    fireEvent.change(screen.getByLabelText(/Companion username/i), { target: { value: 'root' } });
    fireEvent.click(screen.getByRole('button', { name: /Test connection/i }));

    expect(await screen.findByText(/Connected to Spokarr v0\.14\.0/i)).toBeInTheDocument();
  });
});
