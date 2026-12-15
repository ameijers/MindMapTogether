import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { act } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { layoutMap } from '../map/layoutMap';
import type { MapRole } from '../map/types';
import { strings } from '../strings';
import { ghost, link, node } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { handleKey } from './keys';
import { NodeMenu } from './NodeMenu';

const nodes = [node('root', null), node('a', 'root'), node('a1', 'a'), node('b', 'root')];
const edges = [
  link('ab', 'a', 'b'),
  link('ba1', 'b', 'a1', { status: 'Proposed' }),
  link('old', 'a', 'b', { isDeleted: true }),
];

async function openMenu(nodeId: string, role: MapRole = 'Owner', extra = nodes) {
  const onClosed = vi.fn();
  const opened = await renderInRoom(<NodeMenu onClosed={onClosed} />, {
    map: { nodes: extra, edges },
    role,
  });
  act(() => {
    opened.room.actions.openNodeMenu(nodeId, 10, 10);
  });
  await screen.findByRole('menu', { name: strings.nodeMenu.label(nodeId) });
  return { ...opened, onClosed };
}

const item = (name: string | RegExp) => screen.getByRole('menuitem', { name });

describe('the menu of a node', () => {
  it('offers what can be done with it, and selects it', async () => {
    const { room } = await openMenu('a');

    expect(room.ui.getState().selectedNodeId).toBe('a');
    for (const name of [
      strings.nodeMenu.addChild,
      strings.nodeMenu.addSibling,
      strings.nodeMenu.edit,
      strings.nodeMenu.details,
      strings.nodeMenu.ask,
      strings.nodeMenu.fold,
      strings.canvas.focus,
      strings.nodeMenu.type,
      strings.nodeMenu.priority,
      strings.nodeMenu.group,
      strings.nodeMenu.link,
      strings.nodeMenu.removeLinks(1),
      strings.nodeMenu.delete,
    ]) {
      expect(item(new RegExp(`^${name.replace(/[()…]/g, '.')}`))).toBeInTheDocument();
    }
  });

  it('deletes the node and closes', async () => {
    const { submit, onClosed, room } = await openMenu('a1');

    await userEvent.click(item(new RegExp(`^${strings.nodeMenu.delete}`)));

    expect(submit).toHaveBeenCalledWith({ kind: 'DeleteNode', nodeId: 'a1' });
    await waitFor(() => {
      expect(room.ui.getState().nodeMenu).toBeNull();
    });
    expect(onClosed).toHaveBeenCalled();
  });

  it('removes all links of the node; a suggested one is rejected', async () => {
    const { submit } = await openMenu('b');

    await userEvent.click(item(strings.nodeMenu.removeLinks(2)));

    expect(submit).toHaveBeenCalledWith({ kind: 'DeleteEdge', edgeId: 'ab' });
    expect(submit).toHaveBeenCalledWith({ kind: 'RejectSuggestion', suggestionId: 'ba1' });
    expect(submit).toHaveBeenCalledTimes(2);
  });

  it('offers accept and reject for a suggestion', async () => {
    const { submit } = await openMenu('g', 'Owner', [...nodes, ghost('g', 'a')]);

    expect(screen.queryByRole('menuitem', { name: /^Delete/ })).not.toBeInTheDocument();
    await userEvent.click(item(strings.nodeMenu.accept));

    expect(submit).toHaveBeenCalledWith({ kind: 'AcceptSuggestion', suggestionId: 'g' });
  });

  it('gives somebody who may only read nothing that changes the map', async () => {
    await openMenu('a', 'Viewer');

    expect(item(/^Details/)).toBeInTheDocument();
    expect(item(/^Fold this branch/)).toBeInTheDocument();
    for (const name of [/^Add/, /^Edit/, /^Delete/, /^Link/, /^Type/, /^Ask/]) {
      expect(screen.queryByRole('menuitem', { name })).not.toBeInTheDocument();
    }
  });

  it('makes a link to the node that is chosen next, by click or Enter', async () => {
    const { room } = await openMenu('a');

    await userEvent.click(item(strings.nodeMenu.link));
    expect(room.ui.getState().linkFrom).toBe('a');

    room.actions.select('b');
    const { view } = room.map.getState();
    const layout = view
      ? layoutMap(view, { sizes: new Map(), collapsed: new Set(), focusId: null })
      : new Map();
    const press = (key: string) =>
      handleKey(
        { key, ctrlKey: false, metaKey: false, shiftKey: false, altKey: false },
        room,
        layout,
      );

    expect(press('Enter')).toBe(true);
    expect(room.ui.getState().newLink).toEqual({ fromId: 'a', toId: 'b' });
    expect(room.ui.getState().linkFrom).toBeNull();

    room.actions.linkFrom('a');
    expect(press('Escape')).toBe(true);
    expect(room.ui.getState().linkFrom).toBeNull();
    expect(room.ui.getState().selectedNodeId).toBe('b');
  });
});
