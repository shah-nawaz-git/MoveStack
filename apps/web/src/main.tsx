import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { RouterProvider } from 'react-router/dom';
import { ToastProvider } from './components/ui';
import { router } from './app/router';
import { isApiError } from './api/http';
import './styles/tokens.css';
import './styles/global.css';

const rootElement = document.getElementById('root');
if (!rootElement) {
  throw new Error('Root element was not found.');
}

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // Do not hammer the API after a definitive 4xx; network blips still retry.
      retry: (failureCount, error) =>
        !(isApiError(error) && error.status < 500) && failureCount < 2,
      staleTime: 10_000,
      refetchOnWindowFocus: true,
    },
  },
});

createRoot(rootElement).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>
  </StrictMode>,
);
