import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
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

describe('Requests workflow', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('submits a new eBook request from Book detail page', async () => {
    window.location.hash = '#/book/hc%3A427390';
    let postedRef: unknown = null;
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
            description: 'Sci-fi.',
            genres: ['Science Fiction'],
            coverUrl: null,
            coverSmallUrl: null,
            rating: 4.8,
            sourceUrl: null,
            provider: 'Hardcover',
            status: null,
          },
        }),
      ),
      http.post('*/api/requests', async ({ request }) => {
        const body: unknown = await request.json();
        postedRef = body;
        return HttpResponse.json({
          request: {
            id: '0195f7a0-0000-7000-8000-000000000099',
            bookRef: 'hc:427390',
            title: 'Project Hail Mary',
            primaryAuthor: 'Andy Weir',
            isbn13: '9780593135204',
            coverImage: null,
            preferredFormat: 'Epub',
            status: 'Downloading',
            progress: 0,
            eta: null,
            isStalled: false,
            messageCode: null,
            acquisitionClient: 'Chaptarr',
            libraryLink: null,
            canDownload: false,
            requestedByUsername: 'john',
            decidedByUsername: 'john',
            createdAt: '2026-11-29T12:00:00Z',
            updatedAt: '2026-11-29T12:00:00Z',
          },
        });
      }),
    );

    renderApp();

    const button = await screen.findByRole('button', { name: 'Request eBook' });
    fireEvent.click(button);

    expect(await screen.findByText(/Request created \(Downloading\)/)).toBeInTheDocument();
    expect(postedRef).toEqual({ bookRef: 'hc:427390', preferredFormat: 'Epub' });
  });

  it('renders Requests page with pending Approve action for managers', async () => {
    window.location.hash = '#/requests';
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 1,
          user: ownerUser,
          sso: null,
        }),
      ),
      http.get('*/api/requests', () =>
        HttpResponse.json({
          requests: [
            {
              id: '0195f7a0-0000-7000-8000-000000000055',
              bookRef: 'ol:OL123W',
              title: 'Dune',
              primaryAuthor: 'Frank Herbert',
              isbn13: '9780441172719',
              coverImage: null,
              preferredFormat: 'Epub',
              status: 'Pending',
              progress: 0,
              eta: null,
              isStalled: false,
              messageCode: null,
              acquisitionClient: null,
              libraryLink: null,
              canDownload: false,
              requestedByUsername: 'alice',
              decidedByUsername: null,
              createdAt: '2026-11-29T12:00:00Z',
              updatedAt: '2026-11-29T12:00:00Z',
            },
          ],
        }),
      ),
    );

    renderApp();

    expect(await screen.findByRole('heading', { name: 'All eBook Requests' })).toBeInTheDocument();
    expect(await screen.findByText('Dune')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Approve' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Decline' })).toBeInTheDocument();
  });
});
