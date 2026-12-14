import { screen, render, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { expect, it } from 'vitest';
import { BackendContext } from './api/backend';
import { AppProviders } from './AppProviders';
import { MapsPage } from './maps/MapsPage';
import { strings } from './strings';
import { fakeBackend, mapInfo } from './test/testRoom';

it('lets screen readers read the room after a dialog has led to it', async () => {
  const { backend } = fakeBackend({
    listMaps: () => Promise.resolve([]),
    createMap: () => Promise.resolve({ ...mapInfo, id: 'new' }),
  });
  const router = createMemoryRouter([
    { path: '/', Component: MapsPage },
    // Without any Fluent UI, like the moment in which the room is still loading.
    { path: '/maps/:mapId', element: <p>The room</p> },
  ]);
  render(
    <AppProviders>
      <BackendContext value={backend}>
        <RouterProvider router={router} />
      </BackendContext>
    </AppProviders>,
  );
  const user = userEvent.setup();

  await user.click(await screen.findByRole('button', { name: strings.maps.newMap }));
  await user.type(await screen.findByRole('textbox', { name: strings.maps.topic }), 'Garden');
  // The dialog hides the rest of the page a moment after it opens.
  await waitFor(() => {
    expect(document.querySelector('body > div[aria-hidden=true]')).not.toBeNull();
  });
  await user.click(screen.getByRole('button', { name: strings.maps.create }));

  const room = await screen.findByText('The room');
  await waitFor(() => {
    expect(room.closest('[aria-hidden=true]')).toBeNull();
  });
});
