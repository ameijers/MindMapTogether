import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createHashRouter, RouterProvider } from 'react-router';
import { BackendContext } from '../api/backend';
import { AppProviders } from '../AppProviders';
import '../index.css';
import { routes } from '../routes';
import { createDemoBackend } from './demoBackend';

// demo.html?role=Viewer shows what somebody sees who may only read; demo.html?big#/maps/big opens a
// map of 500 nodes.
const query = new URLSearchParams(window.location.search);
const backend = createDemoBackend(
  query.get('role') === 'Viewer' ? 'Viewer' : 'Owner',
  query.has('big'),
);
const container = document.getElementById('root');

if (container) {
  createRoot(container).render(
    <StrictMode>
      <AppProviders>
        <BackendContext value={backend}>
          <RouterProvider router={createHashRouter(routes)} />
        </BackendContext>
      </AppProviders>
    </StrictMode>,
  );
}
