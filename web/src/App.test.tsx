import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from './App.tsx';
import { server } from './test/setup.ts';

describe('App', () => {
  it('renders backend status returned by /api/status', async () => {
    server.use(
      http.get('*/api/status', () =>
        HttpResponse.json({
          version: '0.1.0',
          setupRequired: true,
          requestCount: 0,
        }),
      ),
    );

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <App />
      </QueryClientProvider>,
    );

    expect(await screen.findByText(/Backend connected/)).toBeInTheDocument();
    expect(screen.getByText(/First-run owner setup pending/)).toBeInTheDocument();
  });
});
