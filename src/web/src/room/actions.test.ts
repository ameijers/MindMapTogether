import { describe, expect, it } from 'vitest';
import { ghost, node } from '../test/mapFixture';
import { openTestRoom } from '../test/testRoom';

const map = {
  nodes: [
    node('root', null),
    node('a', 'root'),
    node('a1', 'a', { manualPosition: { x: 5, y: 5 } }),
    node('b', 'root', { order: 1, manualPosition: { x: 1, y: 2 } }),
    ghost('g', 'root', { order: 2 }),
  ],
};

async function open() {
  const { room, submit } = await openTestRoom({ map });
  // They go to the server one after another.
  const sent = async (count: number) => {
    const { pending } = room.map.getState();
    expect(pending).toHaveLength(count);
    await Promise.resolve();
    return pending.map((operation) => operation.payload);
  };
  return { room, submit, sent };
}

describe('dropping a node', () => {
  it('remembers the place when there is nothing underneath', async () => {
    const { room, sent } = await open();

    room.actions.drop('a', { x: 10.4, y: -3.6 }, null);

    expect(await sent(1)).toEqual([
      { kind: 'SetNodePosition', nodeId: 'a', position: { x: 10, y: -4 } },
    ]);
  });

  it('moves it below the node that it is dropped on, without its old place', async () => {
    const { room, sent } = await open();

    room.actions.drop('b', { x: 0, y: 0 }, 'a');

    expect(await sent(2)).toEqual([
      { kind: 'SetNodePosition', nodeId: 'b', position: null },
      { kind: 'MoveNode', nodeId: 'b', newParentId: 'a' },
    ]);
  });

  it('keeps no place in focus mode, where the map looks different', async () => {
    const { room, sent } = await open();
    room.actions.setUi({ focusId: 'a' });

    room.actions.drop('a1', { x: 50, y: 50 }, null);

    expect(await sent(0)).toEqual([]);
  });
});

describe('other actions', () => {
  it('auto-layout forgets every place that was set by hand', async () => {
    const { room, sent } = await open();

    room.actions.resetLayout();

    expect(await sent(2)).toEqual([
      { kind: 'SetNodePosition', nodeId: 'a1', position: null },
      { kind: 'SetNodePosition', nodeId: 'b', position: null },
    ]);
  });

  it('adds nothing below a suggestion', async () => {
    const { room } = await open();

    room.actions.addChild('g');

    expect(room.ui.getState().draft).toBeNull();
  });

  it('links two nodes after choosing a relation', async () => {
    const { room, sent } = await open();

    room.actions.startLink('a', 'b');
    room.actions.finishLink(null);
    expect(await sent(0)).toEqual([]);

    room.actions.startLink('a', 'b');
    room.actions.finishLink('Supports');
    expect(await sent(1)).toMatchObject([
      { kind: 'AddEdge', fromId: 'a', toId: 'b', relation: 'Supports' },
    ]);
  });

  it('unfolds what is above a node before showing it', async () => {
    const { room } = await open();
    room.actions.toggleCollapsed('a');
    room.actions.setUi({ focusId: 'b' });

    room.actions.reveal('a1');

    expect(room.ui.getState()).toMatchObject({ selectedNodeId: 'a1', focusId: null });
    expect(room.ui.getState().collapsed.size).toBe(0);
  });
});
