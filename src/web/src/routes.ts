import type { RouteObject } from 'react-router';
import { ErrorPage, LoadingPage } from './common/ErrorPage';
import { MapsPage } from './maps/MapsPage';

export const routes: RouteObject[] = [
  {
    ErrorBoundary: ErrorPage,
    HydrateFallback: LoadingPage,
    children: [
      {
        path: '/maps/:mapId',
        // The canvas and chat are large; the list of maps does not have to wait for them.
        lazy: async () => ({ Component: (await import('./room/RoomPage')).RoomPage }),
      },
      { path: '*', Component: MapsPage },
    ],
  },
];
