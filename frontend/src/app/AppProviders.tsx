import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useEffect, useState, type ReactNode } from 'react';
import { ApiError, setUnauthorizedListener } from '@/lib/api/client';
import { I18nProvider } from '@/lib/i18n/I18nProvider';
import { Toaster } from '@/components/ui/Toaster';
import { ME_KEY } from './auth';

export function AppProviders({ children }: { children: ReactNode }) {
  const [client] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: 30_000,
            refetchOnWindowFocus: true,
            retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
          },
          mutations: { retry: false },
        },
      }),
  );

  useEffect(() => {
    // A 401 on any artist endpoint means the session ended: clear "me" so RequireAuth redirects to sign-in.
    setUnauthorizedListener(() => client.setQueryData(ME_KEY, null));
    return () => setUnauthorizedListener(null);
  }, [client]);

  return (
    <QueryClientProvider client={client}>
      <I18nProvider>
        {children}
        <Toaster />
      </I18nProvider>
    </QueryClientProvider>
  );
}
