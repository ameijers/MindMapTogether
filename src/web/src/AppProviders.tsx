import { AriaLiveAnnouncer, FluentProvider, useFocusFinders } from '@fluentui/react-components';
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
 * Keeps Fluent UI's focus management running between two screens. It stops when no component uses it,
 * and then forgets that a dialog has hidden the rest of the page from screen readers.
 */
function FocusManagement() {
  useFocusFinders();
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
      {/* Message bars and notices tell screen readers about themselves through this. */}
      <AriaLiveAnnouncer>
        <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
      </AriaLiveAnnouncer>
    </FluentProvider>
  );
}
