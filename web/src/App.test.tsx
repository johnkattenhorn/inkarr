import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it } from 'vitest';
import { App } from './App.tsx';
import { server } from './test/setup.ts';

function renderApp() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <App />
    </QueryClientProvider>,
  );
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

describe('App', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('shows owner setup wizard when setupRequired is true', async () => {
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: true,
          requestCount: 0,
          user: null,
          sso: null,
        }),
      ),
    );

    renderApp();

    expect(await screen.findByText(/Welcome to Inkarr/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Create owner account/ })).toBeInTheDocument();
  });

  it('shows login page with SSO button when OIDC is enabled', async () => {
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 0,
          user: null,
          sso: { buttonLabel: 'Authentik', hidePasswordForm: false, autoLaunch: false },
        }),
      ),
    );

    renderApp();

    expect(await screen.findByText(/Sign in to Inkarr/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Sign in with Authentik/ })).toBeInTheDocument();
  });

  it('shows Discover rows and admin navigation for signed-in owner', async () => {
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 3,
          user: ownerUser,
          sso: null,
        }),
      ),
      http.get('*/api/reader/progress', () => HttpResponse.json({ items: [] })),
      http.get('*/api/catalog/discover', () =>
        HttpResponse.json({
          primaryProvider: 'Hardcover',
          rows: [
            {
              id: 'popular',
              title: 'Popular now',
              kind: 'popular',
              queryName: null,
              error: null,
              items: [
                {
                  ref: 'hc:427390',
                  title: 'Project Hail Mary',
                  subtitle: null,
                  authors: ['Andy Weir'],
                  series: [],
                  isbn13: '9780593135204',
                  isbn10: null,
                  pages: 496,
                  releaseDate: '2021-05-04',
                  language: 'en',
                  publisher: 'Ballantine',
                  description: null,
                  genres: ['Science Fiction'],
                  coverUrl: null,
                  coverSmallUrl: null,
                  rating: 4.7,
                  sourceUrl: null,
                  provider: 'Hardcover',
                  status: null,
                },
              ],
            },
          ],
        }),
      ),
    );

    renderApp();

    expect(await screen.findByText(/Project Hail Mary/)).toBeInTheDocument();
    expect(screen.getByText(/Catalog: Hardcover/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Users & Invites/ })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Settings/ })).toBeInTheDocument();
  });

  it('renders Book detail page with metadata and series link', async () => {
    window.location.hash = '#/book/hc%3A427390';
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
      http.get('*/api/catalog/books/*', () =>
        HttpResponse.json({
          book: {
            ref: 'hc:427390',
            title: 'The Way of Kings',
            subtitle: null,
            authors: ['Brandon Sanderson'],
            series: [{ title: 'The Stormlight Archive', sequence: '1' }],
            isbn13: '9780765326355',
            isbn10: null,
            pages: 1007,
            releaseDate: '2010-08-31',
            language: 'en',
            publisher: 'Tor Books',
            description: 'Epic fantasy on Roshar.',
            genres: ['Fantasy'],
            coverUrl: null,
            coverSmallUrl: null,
            rating: 4.8,
            sourceUrl: 'https://hardcover.app/books/the-way-of-kings',
            provider: 'Hardcover',
            status: null,
          },
        }),
      ),
    );

    renderApp();

    expect(await screen.findByRole('heading', { name: 'The Way of Kings' })).toBeInTheDocument();
    expect(screen.getByText('9780765326355')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'The Stormlight Archive' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Request eBook' })).toBeEnabled();
  });
});

describe('App sign-out', () => {
  it('transitions back to Sign in screen immediately when Sign out is clicked', async () => {
    let signedIn = true;
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 0,
          user: signedIn ? ownerUser : null,
          sso: null,
        }),
      ),
      http.get('*/api/reader/progress', () => HttpResponse.json({ items: [] })),
      http.get('*/api/catalog/discover', () =>
        HttpResponse.json({ primaryProvider: 'Hardcover', rows: [] }),
      ),
      http.post('*/api/auth/logout', () => {
        signedIn = false;
        return HttpResponse.json({ ok: true });
      }),
    );

    renderApp();

    const signOutBtn = await screen.findByRole('button', { name: 'Sign out' });
    signOutBtn.click();

    expect(await screen.findByText(/Sign in to Inkarr/)).toBeInTheDocument();
  });
});
