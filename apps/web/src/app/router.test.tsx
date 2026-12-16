import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import { createMemoryRouter } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { ToastProvider } from '../components/ui';
import { routes } from './router';

beforeEach(() => {
  vi.spyOn(globalThis, 'fetch').mockResolvedValue(
    new Response(JSON.stringify({ kind: 'anonymous', csrfToken: 't' }), {
      status: 200,
      headers: { 'Content-Type': 'application/json' },
    }),
  );
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

function renderAt(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  return render(
    <QueryClientProvider
      client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}
    >
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
}

test('landing page explains the product and offers a guest start', async () => {
  renderAt('/');
  expect(
    await screen.findByRole('heading', { level: 1, name: /know how it all fits/i }),
  ).toBeInTheDocument();
  expect(screen.getByRole('link', { name: /start planning — no account needed/i })).toHaveAttribute(
    'href',
    '/start',
  );
  expect(screen.getByRole('link', { name: 'Skip to main content' })).toBeInTheDocument();
});

test('unknown paths render the not-found page', async () => {
  renderAt('/does-not-exist');
  expect(
    await screen.findByRole('heading', { level: 1, name: 'Page not found' }),
  ).toBeInTheDocument();
});
