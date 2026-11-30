import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it } from 'vitest';
import { App } from './App.tsx';
import { LibrarySettingsPanel } from './pages/LibrarySettingsPanel.tsx';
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

describe('Library adapters — Kavita, Komga, and Calibre-Web / CWA', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('allows selecting Kavita in Library settings and testing connection', async () => {
    server.use(
      http.get('*/api/settings/library', () =>
        HttpResponse.json({
          provider: 'LocalFolder',
          serverAddress: '',
          publicAddress: '',
          username: '',
          hasApiKey: false,
          libraryId: '',
          libraryDirectory: '/ebooks',
        }),
      ),
      http.post('*/api/settings/library/test', () =>
        HttpResponse.json({
          result: {
            provider: 'Kavita',
            summary: 'Connected to Kavita.',
            itemCount: 12,
          },
        }),
      ),
    );

    renderWithQuery(<LibrarySettingsPanel />);

    const select = await screen.findByLabelText(/Library provider/i);
    fireEvent.change(select, { target: { value: 'Kavita' } });

    const serverInput = screen.getByPlaceholderText('http://kavita:5000');
    fireEvent.change(serverInput, { target: { value: 'http://kavita:5000' } });
    fireEvent.click(screen.getByRole('button', { name: /Test library/i }));

    expect(await screen.findByText(/Connected to Kavita\./i)).toBeInTheDocument();
  });

  it('shows Username field for Komga and Calibre-Web and tests Calibre-Web connection', async () => {
    let testedPayload: unknown = null;
    server.use(
      http.get('*/api/settings/library', () =>
        HttpResponse.json({
          provider: 'LocalFolder',
          serverAddress: '',
          publicAddress: '',
          username: '',
          hasApiKey: false,
          libraryId: '',
          libraryDirectory: '/ebooks',
        }),
      ),
      http.post('*/api/settings/library/test', async ({ request }) => {
        testedPayload = await request.json();
        return HttpResponse.json({
          result: {
            provider: 'CalibreWeb',
            summary: 'Connected to Calibre-Web / CWA.',
            itemCount: 4,
          },
        });
      }),
    );

    renderWithQuery(<LibrarySettingsPanel />);

    const select = await screen.findByLabelText(/Library provider/i);
    fireEvent.change(select, { target: { value: 'Komga' } });
    expect(screen.getByPlaceholderText('http://komga:25600')).toBeInTheDocument();
    expect(screen.getByLabelText(/^Username/i)).toBeInTheDocument();

    fireEvent.change(select, { target: { value: 'CalibreWeb' } });
    fireEvent.change(screen.getByPlaceholderText('http://calibre-web-automated:8083'), {
      target: { value: 'http://cwa:8083' },
    });
    fireEvent.change(screen.getByLabelText(/^Username/i), { target: { value: 'reader' } });
    fireEvent.click(screen.getByRole('button', { name: /Test library/i }));

    expect(await screen.findByText(/Connected to Calibre-Web \/ CWA\./i)).toBeInTheDocument();
    expect(testedPayload).toMatchObject({ provider: 'CalibreWeb', username: 'reader' });
  });

  it('renders Read in Kavita deep link on available books', async () => {
    window.location.hash = '#/book/hc%3A1';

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
          enabled: false,
          state: 'disabled',
          canRequest: false,
          match: null,
          searchLink: null,
          errorMessage: null,
        }),
      ),
      http.get('*/api/catalog/books/*', () =>
        HttpResponse.json({
          book: {
            ref: 'hc:1',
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
              readLink: 'https://kavita.khn.family/library/7/series/42',
              canDownload: false,
              libraryProvider: 'Kavita',
            },
          },
        }),
      ),
    );

    renderWithQuery(<App />);

    const readLink = await screen.findByRole('link', { name: /Read in Kavita/i });
    expect(readLink).toHaveAttribute('href', 'https://kavita.khn.family/library/7/series/42');
  });
});
