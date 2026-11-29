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

const sampleNotFoundRequest = {
  id: '0195f7a0-0000-7000-8000-000000000055',
  bookRef: 'ol:OL123W',
  title: 'Dune',
  primaryAuthor: 'Frank Herbert',
  isbn13: '9780441172719',
  coverImage: null,
  preferredFormat: 'Epub',
  status: 'NotFound',
  progress: 0,
  eta: null,
  isStalled: false,
  messageCode: 'no_auto_pick_release',
  acquisitionClient: null,
  libraryLink: null,
  canDownload: false,
  requestedByUsername: 'john',
  decidedByUsername: 'john',
  createdAt: '2026-11-29T12:00:00Z',
  updatedAt: '2026-11-29T12:00:00Z',
};

describe('Milestone 4 direct indexers and manual requests', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('creates a manual eBook request from Requests page', async () => {
    window.location.hash = '#/requests';
    let posted: unknown = null;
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
      http.get('*/api/requests', () => HttpResponse.json({ requests: [] })),
      http.post('*/api/requests/manual', async ({ request }) => {
        posted = await request.json();
        return HttpResponse.json({
          request: {
            id: '0195f7a0-0000-7000-8000-000000000088',
            bookRef: 'manual:abc123',
            title: 'Obscure Zine',
            primaryAuthor: 'Indie Writer',
            isbn13: null,
            coverImage: null,
            preferredFormat: 'Epub',
            status: 'Searching',
            progress: 0,
            eta: null,
            isStalled: false,
            messageCode: null,
            acquisitionClient: null,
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

    fireEvent.click(await screen.findByRole('button', { name: '+ Manual Request' }));
    fireEvent.change(screen.getByLabelText('Book title'), { target: { value: 'Obscure Zine' } });
    fireEvent.change(screen.getByLabelText('Primary author'), {
      target: { value: 'Indie Writer' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Submit manual request' }));

    expect(
      await screen.findByText(/Manual request created for "Obscure Zine"/),
    ).toBeInTheDocument();
    expect(posted).toEqual({
      title: 'Obscure Zine',
      primaryAuthor: 'Indie Writer',
      isbn13: null,
      preferredFormat: 'Epub',
    });
  });

  it('opens View releases drawer and grabs a scored EPUB release', async () => {
    window.location.hash = '#/requests';
    let grabbedBody: unknown = null;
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
      http.get('*/api/requests', () => HttpResponse.json({ requests: [sampleNotFoundRequest] })),
      http.get('*/api/requests/*/releases', () =>
        HttpResponse.json({
          query: 'Dune Frank Herbert',
          hasUsenetClient: true,
          hasTorrentClient: false,
          releases: [
            {
              releaseKey: 'rel-1',
              title: 'Dune - Frank Herbert [EPUB]',
              indexer: 'NZBGeek',
              protocol: 'usenet',
              downloadUri: 'https://nzb.example.com/dune.nzb',
              infoUri: null,
              sizeBytes: 2_400_000,
              seeders: null,
              publishDate: null,
              score: 90,
              autoPickAllowed: true,
              positiveSignals: ['epub', 'author'],
              negativeSignals: [],
            },
          ],
        }),
      ),
      http.post('*/api/requests/*/grab', async ({ request }) => {
        grabbedBody = await request.json();
        return HttpResponse.json({
          request: {
            ...sampleNotFoundRequest,
            status: 'Downloading',
            messageCode: null,
            acquisitionClient: 'sabnzbd',
          },
        });
      }),
    );

    renderApp();

    fireEvent.click(await screen.findByRole('button', { name: 'View releases' }));
    expect(await screen.findByText('Dune - Frank Herbert [EPUB]')).toBeInTheDocument();
    expect(screen.getByText('Score 90')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Grab' }));
    expect(await screen.findByText(/Sent to sabnzbd/)).toBeInTheDocument();
    expect(grabbedBody).toEqual({
      protocol: 'usenet',
      downloadAddress: 'https://nzb.example.com/dune.nzb',
      releaseTitle: 'Dune - Frank Herbert [EPUB]',
    });
  });
});
