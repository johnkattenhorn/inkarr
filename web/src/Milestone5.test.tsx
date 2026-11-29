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

describe('Milestone 5 follows and reading list', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('adds a followed author from Follows page', async () => {
    window.location.hash = '#/follows';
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
      http.get('*/api/follows', () => HttpResponse.json({ follows: [] })),
      http.post('*/api/follows', () =>
        HttpResponse.json({
          follow: {
            id: '0195f7a0-0000-7000-8000-000000000077',
            kind: 'Author',
            targetName: 'Brandon Sanderson',
            autoRequest: true,
            seenCount: 12,
            lastCheckedAt: '2026-11-29T12:00:00Z',
            createdAt: '2026-11-29T12:00:00Z',
          },
        }),
      ),
    );

    renderApp();

    const input = await screen.findByLabelText('Author or series name');
    fireEvent.change(input, { target: { value: 'Brandon Sanderson' } });
    fireEvent.click(screen.getByRole('button', { name: 'Follow' }));

    expect(await screen.findByText(/Following Author: Brandon Sanderson/)).toBeInTheDocument();
  });

  it('renders synced Reading List entries with one-click Request eBook', async () => {
    window.location.hash = '#/reading-list';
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
      http.get('*/api/reading-list', () =>
        HttpResponse.json({
          entries: [
            {
              id: '0195f7a0-0000-7000-8000-000000000066',
              source: 'Goodreads',
              externalId: '42',
              title: 'Children of Time',
              primaryAuthor: 'Adrian Tchaikovsky',
              isbn13: '9781447273301',
              matchedBookRef: null,
              requestId: null,
              lastSyncedAt: '2026-11-29T12:00:00Z',
            },
          ],
        }),
      ),
    );

    renderApp();

    expect(await screen.findByText('Children of Time')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Request eBook' })).toBeEnabled();
  });
});
