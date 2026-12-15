import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import type { MapApi } from '../api/backend';
import { SignInNeededError } from '../api/hubConnection';
import { ApiError } from '../api/httpApi';
import { strings } from '../strings';
import { fakeBackend, mapInfo, renderApp } from '../test/testRoom';
import { MapsPage } from './MapsPage';

function open(api: Partial<MapApi>) {
  const { backend } = fakeBackend(api);
  const router = createMemoryRouter([
    { path: '/', Component: MapsPage },
    { path: '/maps/:mapId', element: <p>The room</p> },
  ]);
  renderApp(<RouterProvider router={router} />, backend);
  return { router, backend };
}

describe('MapsPage', () => {
  it('lists the maps with a link to each', async () => {
    open({ listMaps: () => Promise.resolve([mapInfo, { ...mapInfo, id: '2', title: 'Garden' }]) });

    expect(await screen.findByRole('link', { name: 'Coffee bar' })).toHaveAttribute(
      'href',
      '/maps/map',
    );
    expect(screen.getByRole('link', { name: 'Garden' })).toBeInTheDocument();
  });

  it('creates a map and opens it', async () => {
    const createMap = vi.fn(() => Promise.resolve({ ...mapInfo, id: 'new' }));
    const { router } = open({ listMaps: () => Promise.resolve([]), createMap });
    const user = userEvent.setup();

    expect(await screen.findByText(strings.maps.empty)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: strings.maps.newMap }));
    const create = await screen.findByRole('button', { name: strings.maps.create });
    expect(create).toBeDisabled();
    await user.type(screen.getByRole('textbox', { name: strings.maps.topic }), ' Garden ');
    await user.type(screen.getByRole('textbox', { name: strings.maps.goal }), 'A plan');
    await user.selectOptions(screen.getByRole('combobox'), 'Plan');
    await user.click(create);

    expect(createMap).toHaveBeenCalledWith({
      title: 'Garden',
      goal: 'A plan',
      outcomeType: 'Plan',
    });
    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/maps/new');
    });
  });

  it('deletes a map only after a confirmation', async () => {
    const deleteMap = vi.fn(() => Promise.resolve());
    open({ deleteMap });
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: strings.maps.more('Coffee bar') }));
    await user.click(await screen.findByRole('menuitem', { name: strings.maps.delete }));
    const dialog = await screen.findByRole('alertdialog');
    expect(deleteMap).not.toHaveBeenCalled();

    await user.click(within(dialog).getByRole('button', { name: strings.maps.delete }));
    expect(deleteMap).toHaveBeenCalledWith('map');
    expect(await screen.findByText(strings.maps.empty)).toBeInTheDocument();
  });

  it('brings back a map that the owner deleted', async () => {
    const restoreMap = vi.fn(() => Promise.resolve(mapInfo));
    const listMaps = vi.fn(() => Promise.resolve([]));
    open({
      listMaps,
      listDeletedMaps: () =>
        Promise.resolve([
          { map: { ...mapInfo, title: 'Old plan' }, deletedAt: new Date().toISOString() },
        ]),
      restoreMap,
    });

    const section = await screen.findByRole('region', { name: strings.maps.deleted });
    await userEvent.click(
      within(section).getByRole('button', { name: strings.maps.restoreLabel('Old plan') }),
    );

    expect(restoreMap).toHaveBeenCalledWith('map');
    await waitFor(() => {
      expect(listMaps).toHaveBeenCalledTimes(2);
    });
  });

  it('shows nothing about deleted maps when there are none', async () => {
    open({});

    expect(await screen.findByRole('link', { name: 'Coffee bar' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: strings.maps.deleted })).not.toBeInTheDocument();
  });

  it('does not offer deleting to somebody who is not the owner', async () => {
    open({ listMaps: () => Promise.resolve([{ ...mapInfo, myRole: 'Editor' }]) });

    await screen.findByRole('link', { name: 'Coffee bar' });

    expect(
      screen.queryByRole('button', { name: strings.maps.more('Coffee bar') }),
    ).not.toBeInTheDocument();
  });

  it('asks to sign in again when that is the problem', async () => {
    const { backend } = open({ listMaps: () => Promise.reject(new SignInNeededError()) });

    await userEvent.click(await screen.findByRole('button', { name: strings.signIn.signIn }));

    expect(screen.getByText(strings.signIn.expired)).toBeInTheDocument();
    expect(backend.signIn).toHaveBeenCalled();
  });

  it('imports a map file and opens the new map', async () => {
    const importMap = vi.fn(() => Promise.resolve({ ...mapInfo, id: 'imported' }));
    const { router } = open({ importMap });
    const file = new File(['{}'], 'Coffee bar.json', { type: 'application/json' });

    await userEvent.upload(
      screen.getByLabelText(strings.exports.import, { selector: 'input' }),
      file,
    );

    expect(importMap).toHaveBeenCalledWith(file);
    await waitFor(() => {
      expect(router.state.location.pathname).toBe('/maps/imported');
    });
  });

  it('explains why a map file could not be imported', async () => {
    const importMap = vi.fn(() =>
      Promise.reject(
        new ApiError(400, 'This is not a map that was exported from MindMapTogether.'),
      ),
    );
    open({ importMap });

    await userEvent.upload(
      screen.getByLabelText(strings.exports.import, { selector: 'input' }),
      new File(['nonsense'], 'notes.json', { type: 'application/json' }),
    );

    expect(
      await screen.findByText(
        strings.exports.importFailed('This is not a map that was exported from MindMapTogether.'),
      ),
    ).toBeInTheDocument();
  });
});
