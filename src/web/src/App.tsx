import { useState } from 'react';
import { createBrowserRouter, RouterProvider } from 'react-router';
import { AppProviders } from './AppProviders';
import { SignInGate } from './auth/SignInGate';
import { routes } from './routes';

export function App() {
  const [router] = useState(() => createBrowserRouter(routes));
  return (
    <AppProviders>
      <SignInGate>
        <RouterProvider router={router} />
      </SignInGate>
    </AppProviders>
  );
}
