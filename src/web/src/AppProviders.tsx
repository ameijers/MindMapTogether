import { FluentProvider, useModalAttributes } from '@fluentui/react-components';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';
import { ApiError } from './api/httpApi';
import { useSystemTheme } from './theme/useSystemTheme';

function createQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        // "Not found" or "not allowed" stays that way.
        retry: (failures, error) =>
          failures < 2 && !(error instanceof ApiError && error.status < 500),
      },
    },
  });
}

/**
 * Keeps Fluent UI's focus management running, from the start and between two screens. It hides from
 * screen readers what isn't in the open dialog. When it starts together with the first dialog, it can
 * miss that the dialog has the focus, and hides the dialog too. When it stops, it forgets to show the
 * rest of the page again.
 */
export function FocusManagement() {
  useModalAttributes();
  return null;
}

/** What every screen needs, in the real app and on the demo page. */
export function AppProviders({ children }: { readonly children: ReactNode }) {
  const theme = useSystemTheme();
  const [queryClient] = useState(createQueryClient);
  return (
    // A class on this element would also end up on every tooltip and menu.
    <FluentProvider theme={theme}>
      <FocusManagement />
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    </FluentProvider>
  );
}
