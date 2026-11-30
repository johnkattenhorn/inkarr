import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it } from 'vitest';
import { App } from './App.tsx';
import { ProfilePage } from './pages/ProfilePage.tsx';
import { SmtpSettingsPanel } from './pages/SmtpSettingsPanel.tsx';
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

describe('SMTP settings and Send to Kindle', () => {
  afterEach(() => {
    window.location.hash = '';
  });

  it('saves and tests admin SMTP settings', async () => {
    server.use(
      http.get('*/api/settings/smtp', () =>
        HttpResponse.json({
          enabled: false,
          host: '',
          port: 587,
          securityMode: 'StartTls',
          username: '',
          hasPassword: false,
          fromAddress: '',
          fromName: 'Inkarr',
          maxAttachmentMb: 45,
        }),
      ),
      http.post('*/api/settings/smtp/test', () =>
        HttpResponse.json({
          sent: true,
          message: 'Test email sent to admin@example.com.',
        }),
      ),
    );

    renderWithQuery(<SmtpSettingsPanel />);

    const hostInput = await screen.findByLabelText(/SMTP host/i);
    fireEvent.change(hostInput, { target: { value: 'smtp.example.com' } });
    fireEvent.change(screen.getByLabelText(/Test recipient email/i), {
      target: { value: 'admin@example.com' },
    });
    fireEvent.click(screen.getByRole('button', { name: /Send test email/i }));

    expect(await screen.findByText(/Test email sent to admin@example\.com\./i)).toBeInTheDocument();
  });

  it('saves Kindle email on My Reader and sends available EPUB from BookDetailPage', async () => {
    server.use(
      http.get('*/api/profile', () =>
        HttpResponse.json({
          username: 'john',
          preferredFormat: 'Epub',
          hasOpdsToken: false,
          opdsTokenCreatedAt: null,
          kindleEmail: 'john@kindle.com',
          autoSendToKindle: false,
          smtpEnabled: true,
          smtpFromAddress: 'inkarr@example.com',
        }),
      ),
      http.put('*/api/profile', () =>
        HttpResponse.json({
          profile: {
            username: 'john',
            preferredFormat: 'Epub',
            hasOpdsToken: false,
            opdsTokenCreatedAt: null,
            kindleEmail: 'john@kindle.com',
            autoSendToKindle: true,
            smtpEnabled: true,
            smtpFromAddress: 'inkarr@example.com',
          },
        }),
      ),
    );

    renderWithQuery(<ProfilePage />);
    expect(await screen.findByText('inkarr@example.com')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Save Kindle settings/i }));
    expect(await screen.findByText(/Send to Kindle settings saved\./i)).toBeInTheDocument();

    window.location.hash = '#/book/hc%3A42';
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
      http.post('*/api/catalog/books/*/send-to-kindle', () =>
        HttpResponse.json({
          sent: true,
          recipientAddress: 'john@kindle.com',
          fileName: 'Dune - Frank Herbert.epub',
        }),
      ),
    );

    renderWithQuery(<App />);
    const kindleBtn = await screen.findByRole('button', { name: /Send to Kindle/i });
    fireEvent.click(kindleBtn);

    expect(await screen.findByText(/Sent to john@kindle\.com\./i)).toBeInTheDocument();
  });
});
