import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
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

describe('App', () => {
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

  it('shows authenticated shell with admin links for owner', async () => {
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: false,
          requestCount: 3,
          user: {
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
          },
          sso: null,
        }),
      ),
    );

    renderApp();

    expect(await screen.findByText(/Signed in as john/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Users & Invites/ })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Settings/ })).toBeInTheDocument();
  });
});
