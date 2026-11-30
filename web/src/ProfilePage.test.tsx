import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { ProfilePage } from './pages/ProfilePage.tsx';
import { server } from './test/setup.ts';

function renderWithQuery(ui: React.ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
}

describe('My Reader profile and OPDS controls', () => {
  it('generates a one-time OPDS token, revokes it, and saves preferred format', async () => {
    let hasOpdsToken = false;
    let preferredFormat = 'Epub';

    server.use(
      http.get('*/api/profile', () =>
        HttpResponse.json({
          username: 'john',
          preferredFormat,
          hasOpdsToken,
          opdsTokenCreatedAt: hasOpdsToken ? '2026-11-30T08:00:00Z' : null,
          kindleEmail: null,
          autoSendToKindle: false,
          smtpEnabled: false,
          smtpFromAddress: '',
        }),
      ),
      http.put('*/api/profile', async ({ request }) => {
        const body: unknown = await request.json();
        if (
          typeof body === 'object' &&
          body !== null &&
          'preferredFormat' in body &&
          typeof body.preferredFormat === 'string'
        ) {
          preferredFormat = body.preferredFormat;
        }
        return HttpResponse.json({
          profile: {
            username: 'john',
            preferredFormat,
            hasOpdsToken,
            opdsTokenCreatedAt: null,
          },
        });
      }),
      http.post('*/api/profile/opds/rotate', () => {
        hasOpdsToken = true;
        return HttpResponse.json({
          token: 'opds-one-time-token-xyz',
          profile: {
            username: 'john',
            preferredFormat,
            hasOpdsToken: true,
            opdsTokenCreatedAt: '2026-11-30T08:00:00Z',
          },
        });
      }),
      http.delete('*/api/profile/opds', () => {
        hasOpdsToken = false;
        return HttpResponse.json({
          profile: {
            username: 'john',
            preferredFormat,
            hasOpdsToken: false,
            opdsTokenCreatedAt: null,
          },
        });
      }),
    );

    renderWithQuery(<ProfilePage />);

    const genBtn = await screen.findByRole('button', { name: /Generate OPDS token/i });
    fireEvent.click(genBtn);

    expect(await screen.findByText('opds-one-time-token-xyz')).toBeInTheDocument();

    const revokeBtn = await screen.findByRole('button', { name: /Revoke token/i });
    fireEvent.click(revokeBtn);

    expect(await screen.findByText(/OPDS token revoked\./i)).toBeInTheDocument();
    expect(screen.queryByText('opds-one-time-token-xyz')).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText(/Preferred eBook format/i), {
      target: { value: 'Kepub' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Save preferences/i }));

    expect(await screen.findByText(/Reader preferences saved\./i)).toBeInTheDocument();
  });
});
