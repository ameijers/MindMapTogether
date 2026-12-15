import { describe, expect, it, vi } from 'vitest';
import { layoutMap } from '../map/layoutMap';
import type { MapRole } from '../map/types';
import { node } from '../test/mapFixture';
import { openTestRoom } from '../test/testRoom';
import { handleKey } from './keys';

const nodes = [
  node('root', null),
  node('a', 'root'),
  node('a1', 'a'),
  node('b', 'root', { order: 9 }),
];

async function open(role: MapRole = 'Owner') {
  const { room, submit } = await openTestRoom({ map: { nodes }, role });
  return {
    room,
    submit,
    ui: () => room.ui.getState(),
    press: (key: string, modifiers: Partial<KeyboardEvent> = {}) => {
      const { view } = room.map.getState();
      const { collapsed, focusId } = room.ui.getState();
      const layout = view ? layoutMap(view, { sizes: new Map(), collapsed, focusId }) : new Map();
      const plain = { ctrlKey: false, metaKey: false, shiftKey: false, altKey: false };
      return handleKey({ ...plain, key, ...modifiers }, room, layout);
    },
  };
}

describe('Control and G', () => {
  it('makes a group of the selected node and opens its details', async () => {
    const { room, submit, ui, press } = await open();
    room.actions.select('a1');

    expect(press('g', { ctrlKey: true })).toBe(true);

    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({ kind: 'SetGroup', parentId: 'a', nodeIds: ['a1'] }),
    );
    expect(ui().detailsNodeId).toBe('a1');
  });
});

describe('keyboard on the canvas', () => {
  it('Enter adds a sibling right after the selected node', async () => {
    const { room, press, ui, submit } = await open();
    room.actions.select('a');

    expect(press('Enter')).toBe(true);
    expect(ui().draft).toMatchObject({ parentId: 'root', beforeNodeId: 'b' });
    // Nothing is sent before there is a text.
    expect(submit).not.toHaveBeenCalled();

    const nodeId = ui().draft?.nodeId;
    room.actions.finishDraft('  New  ');
    expect(submit).toHaveBeenCalledWith({
      kind: 'AddNode',
      nodeId,
      parentId: 'root',
      beforeNodeId: 'b',
      label: 'New',
    });
    expect(ui().selectedNodeId).toBe(nodeId);
  });

  it('Tab adds a child and unfolds the branch', async () => {
    const { room, press, ui } = await open();
    room.actions.select('a');
    press(' ');
    expect(ui().collapsed.has('a')).toBe(true);

    press('Tab');

    expect(ui().draft).toMatchObject({ parentId: 'a', beforeNodeId: null });
    expect(ui().collapsed.has('a')).toBe(false);
  });

  it('a draft without text leaves nothing behind', async () => {
    const { room, press, ui, submit } = await open();
    room.actions.select('a');
    press('Tab');

    room.actions.finishDraft('   ');

    expect(submit).not.toHaveBeenCalled();
    expect(ui()).toMatchObject({ draft: null, selectedNodeId: 'a' });
  });

  it('Delete removes the node and selects its neighbour', async () => {
    const { room, press, ui, submit } = await open();
    room.actions.select('a');

    press('Delete');

    expect(submit).toHaveBeenCalledWith({ kind: 'DeleteNode', nodeId: 'a' });
    expect(ui().selectedNodeId).toBe('b');
  });

  it('never deletes the central topic', async () => {
    const { room, press, submit } = await open();
    room.actions.select('root');

    press('Delete');

    expect(submit).not.toHaveBeenCalled();
  });

  it('F2 edits, Control+Enter opens the details and Escape deselects', async () => {
    const { room, press, ui } = await open();
    room.actions.select('a');

    press('F2');
    expect(ui().editingNodeId).toBe('a');
    press('Enter', { ctrlKey: true });
    expect(ui().detailsNodeId).toBe('a');
    press('Escape');
    expect(ui()).toMatchObject({ selectedNodeId: null, detailsNodeId: null });
  });

  it('arrows follow the map as it looks on the screen', async () => {
    const { press, ui } = await open();

    press('ArrowRight');
    expect(ui().selectedNodeId).toBe('root');
    press('ArrowRight');
    expect(ui().selectedNodeId).toBe('a');
    press('ArrowRight');
    expect(ui().selectedNodeId).toBe('a1');
    press('ArrowLeft');
    press('ArrowLeft');
    press('ArrowLeft');
    expect(ui().selectedNodeId).toBe('b');
  });

  it('Control+Z takes back the last change of this person', async () => {
    const { room, press, submit } = await open();
    press('z', { ctrlKey: true });
    expect(submit).not.toHaveBeenCalled();

    room.actions.setPriority('a', 'High');
    const { confirmed, pending } = room.map.getState();
    const own = pending[0];
    if (!confirmed || !own) {
      throw new Error('The change is not waiting for the server.');
    }
    room.map.receive({
      id: 'operation',
      mapId: 'map',
      seq: 1,
      type: 'SetPriority',
      actor: room.me,
      payload: own.payload,
      status: 'Accepted',
      runId: null,
      clientOpId: own.clientOpId,
      timestamp: '2026-01-01T10:00:00Z',
      changes: {
        nodes: [node('a', 'root', { priority: 'High' })],
        edges: [],
        proposedChanges: [],
        phase: null,
        outcome: null,
      },
    });

    press('z', { ctrlKey: true });
    await vi.waitFor(() => {
      expect(submit).toHaveBeenLastCalledWith({ kind: 'Undo', operationId: 'operation' });
    });
  });

  it('leaves Tab and Enter to the page when nothing is selected', async () => {
    const { press } = await open();

    expect(press('Tab')).toBe(false);
    expect(press('Enter')).toBe(false);
  });

  it('lets a viewer look around but change nothing', async () => {
    const { room, press, ui, submit } = await open('Viewer');
    room.actions.select('a');

    press('Enter');
    press('Tab');
    press('F2');
    press('Delete');
    expect(ui()).toMatchObject({ draft: null, editingNodeId: null, selectedNodeId: 'a' });
    expect(submit).not.toHaveBeenCalled();

    press(' ');
    expect(ui().collapsed.has('a')).toBe(true);
  });
});
