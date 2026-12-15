import { act, fireEvent, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import type { MapNode, MapRole, Operation } from '../map/types';
import { strings } from '../strings';
import { alice, ghost, link, node } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { Room } from './Room';

function openRoom(role: MapRole = 'Owner') {
  const router = createMemoryRouter([{ path: '/', Component: Room }]);
  return renderInRoom(<RouterProvider router={router} />, {
    map: {
      version: 2,
      nodes: [
        node('root', null, { label: 'Coffee bar' }),
        node('a', 'root', { label: 'Market', tags: ['research'] }),
        node('a1', 'a', { label: 'Offices' }),
        node('a2', 'a', { label: 'Students', order: 1, body: 'Cheap **coffee**' }),
        node('b', 'root', { label: 'Pricing', order: 1, tags: ['money', 'research', 'q3'] }),
        node('c', 'root', { label: 'Team', order: 2 }),
        ghost('g', 'b', { label: 'Pricing per cup' }),
      ],
      edges: [link('l', 'a1', 'c')],
    },
    role,
  });
}

const card = (id: string) => document.querySelector<HTMLElement>(`[data-node="${id}"]`);
const outlineItem = (label: string) =>
  within(screen.getByRole('tree')).getByText(label).closest<HTMLElement>('[role="treeitem"]');

describe('search', () => {
  it('finds text with Ctrl+F and steps through the matches', async () => {
    const { room } = await openRoom();
    const user = userEvent.setup();

    await user.keyboard('{Control>}f{/Control}');
    const box = screen.getByRole('searchbox', { name: strings.search.label });
    expect(box).toHaveFocus();

    await user.type(box, 'pric');
    expect(screen.getByText(strings.search.count(1, 2))).toBeInTheDocument();
    expect(room.ui.getState().selectedNodeId).toBe('b');

    await user.keyboard('{Enter}');
    expect(room.ui.getState().selectedNodeId).toBe('g');
    await user.keyboard('{Shift>}{Enter}{/Shift}');
    expect(room.ui.getState().selectedNodeId).toBe('b');

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('search')).not.toBeInTheDocument();
  });

  it('opens folded branches to show a match', async () => {
    const { room } = await openRoom();
    act(() => {
      room.actions.toggleCollapsed('a');
    });
    expect(card('a1')).toBeNull();

    await userEvent.click(screen.getByRole('button', { name: strings.search.open }));
    await userEvent.type(screen.getByRole('searchbox'), 'offices');

    expect(room.ui.getState().selectedNodeId).toBe('a1');
    expect(room.ui.getState().collapsed.has('a')).toBe(false);
  });
});

describe('tags', () => {
  it('shows two tags on a node, and how many more there are', async () => {
    await openRoom();
    const pricing = card('b');
    expect(within(pricing ?? document.body).getByText('money')).toBeInTheDocument();
    expect(within(pricing ?? document.body).getByText('+1')).toBeInTheDocument();
  });

  it('filters the map on a tag', async () => {
    const { room } = await openRoom();
    await userEvent.click(screen.getByRole('button', { name: strings.left.filters }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'money' }));

    expect(room.ui.getState().filters.tags).toEqual(new Set(['money']));
    expect(card('a')?.className).not.toBe(card('b')?.className);
  });

  it('adds a tag in the details', async () => {
    const { room, submit } = await openRoom();
    act(() => {
      room.actions.select('c');
      room.actions.openDetails('c');
    });

    const input = screen.getByRole('combobox', { name: strings.tags.add });
    await userEvent.type(input, 'people{Enter}');

    expect(submit).toHaveBeenLastCalledWith({ kind: 'UpdateNode', nodeId: 'c', tags: ['people'] });
  });

  it('shows the explanation as Markdown', async () => {
    const { room } = await openRoom();
    act(() => {
      room.actions.select('a2');
      room.actions.openDetails('a2');
    });
    expect(screen.getByText('coffee').tagName).toBe('STRONG');
  });
});

describe('connections', () => {
  it('fades what is not connected to the selected node', async () => {
    const { room } = await openRoom();
    const before = card('b')?.className;
    act(() => {
      room.actions.select('a1');
    });

    // Its parent, and the node it is linked with, stay as they are.
    expect(card('a')?.className).toBe(card('c')?.className);
    expect(card('b')?.className).not.toBe(before);
  });
});

describe('outline', () => {
  it('moves a node in, out, up and down with the keyboard', async () => {
    const { submit } = await openRoom();
    const user = userEvent.setup();
    outlineItem('Pricing')?.focus();

    await user.keyboard('{Tab}');
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'MoveNode',
      nodeId: 'b',
      newParentId: 'a',
      beforeNodeId: null,
    });

    outlineItem('Students')?.focus();
    await user.keyboard('{Alt>}{ArrowUp}{/Alt}');
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'MoveNode',
      nodeId: 'a2',
      newParentId: 'a',
      beforeNodeId: 'a1',
    });

    outlineItem('Offices')?.focus();
    await user.keyboard('{Shift>}{Tab}{/Shift}');
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'MoveNode',
      nodeId: 'a1',
      newParentId: 'root',
      beforeNodeId: expect.any(String) as string,
    });
  });

  it('adds and renames nodes in the list', async () => {
    const { submit } = await openRoom();
    const user = userEvent.setup();
    outlineItem('Team')?.focus();

    await user.keyboard('{Enter}');
    await user.keyboard('Hiring{Enter}');
    expect(submit).toHaveBeenLastCalledWith(
      expect.objectContaining({ kind: 'AddNode', parentId: 'root', label: 'Hiring' }),
    );

    // The list gives the keyboard to the new node first.
    await act(() => new Promise((resolve) => requestAnimationFrame(resolve)));
    expect(outlineItem('Hiring')).toHaveFocus();
    outlineItem('Team')?.focus();
    await user.keyboard('{F2}');
    const editor = within(screen.getByRole('tree')).getByRole('textbox');
    await user.clear(editor);
    await user.type(editor, 'People{Enter}');
    expect(submit).toHaveBeenLastCalledWith({ kind: 'UpdateNode', nodeId: 'c', label: 'People' });
  });

  it('cannot be changed by a viewer', async () => {
    const { submit } = await openRoom('Viewer');
    outlineItem('Pricing')?.focus();
    await userEvent.keyboard('{Tab}{F2}');
    expect(submit).not.toHaveBeenCalled();
  });
});

describe('presenting', () => {
  it('walks through the branches without suggestions, and stops with Escape', async () => {
    const { room, submit } = await openRoom();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: strings.present.start }));
    expect(screen.getByRole('heading', { name: 'Coffee bar', level: 1 })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: strings.search.open })).not.toBeInTheDocument();
    expect(card('g')).toBeNull();

    await user.keyboard('{ArrowRight}{ArrowRight}');
    expect(room.ui.getState().focusId).toBe('a');
    expect(screen.getByText(strings.present.count(3, 3))).toBeInTheDocument();

    // Nothing changes while presenting.
    act(() => {
      room.actions.addChild('a');
    });
    expect(room.ui.getState().draft).toBeNull();

    await user.keyboard('{Escape}');
    expect(room.ui.getState().slide).toBeNull();
    expect(room.ui.getState().focusId).toBeNull();
    expect(submit).not.toHaveBeenCalled();
  });
});

describe('pasting a list', () => {
  it('puts an indented list below the selected node as one change', async () => {
    const { room, submit } = await openRoom();
    act(() => {
      room.actions.select('c');
    });

    fireEvent.paste(screen.getByRole('application', { name: strings.canvas.label }), {
      clipboardData: { getData: () => '- Hiring\n\t- Barista\n- Training' },
    });

    const payload = submit.mock.lastCall?.[0];
    expect(payload).toMatchObject({ kind: 'AddNodes', parentId: 'c' });
    const nodes = payload?.kind === 'AddNodes' ? payload.nodes : [];
    expect(nodes.map((item) => item.label)).toEqual(['Hiring', 'Barista', 'Training']);
    expect(nodes.map((item) => item.parentId)).toEqual([null, nodes[0]?.nodeId, null]);
    expect(screen.getByText(strings.paste.added(3, 'Team'))).toBeInTheDocument();
  });

  it('leaves one line alone, and refuses too long a list', async () => {
    const { room, submit } = await openRoom();
    const canvas = screen.getByRole('application', { name: strings.canvas.label });
    act(() => {
      room.actions.select('c');
    });

    fireEvent.paste(canvas, { clipboardData: { getData: () => 'Just one line' } });
    fireEvent.paste(canvas, {
      clipboardData: {
        getData: () => Array.from({ length: 201 }, (_, i) => `Line ${String(i)}`).join('\n'),
      },
    });

    expect(submit).not.toHaveBeenCalled();
    expect(screen.getByText(strings.paste.tooMany(201))).toBeInTheDocument();
  });
});

describe('layout', () => {
  it('changes the layout for everybody, after a question when nodes were placed by hand', async () => {
    const updateSettings = vi.fn(() => Promise.resolve());
    const { room, submit } = await renderInRoom(
      <RouterProvider router={createMemoryRouter([{ path: '/', Component: Room }])} />,
      {
        map: {
          nodes: [
            node('root', null, { label: 'Coffee bar' }),
            node('a', 'root', { label: 'Market', manualPosition: { x: 500, y: 40 } }),
          ],
        },
        api: { updateSettings },
      },
    );
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: strings.canvas.layout }));
    await user.click(screen.getByRole('menuitemradio', { name: strings.canvas.layouts.Down }));
    const dialog = await screen.findByRole('dialog', { name: strings.canvas.changeLayoutTitle });
    expect(updateSettings).not.toHaveBeenCalled();

    await user.click(within(dialog).getByRole('button', { name: strings.canvas.changeLayout }));

    expect(submit).toHaveBeenCalledWith({ kind: 'SetNodePosition', nodeId: 'a', position: null });
    expect(updateSettings).toHaveBeenCalledWith('map', { layout: 'Down' });
    expect(room.live.getState().settings.layout).toBe('Down');
  });
});

describe('tasks', () => {
  it('sets the owner and the date of an action in the details', async () => {
    const { room, submit } = await renderInRoom(
      <RouterProvider router={createMemoryRouter([{ path: '/', Component: Room }])} />,
      {
        map: {
          nodes: [node('root', null), node('call', 'root', { label: 'Call', type: 'Action' })],
        },
      },
    );
    act(() => {
      room.actions.select('call');
      room.actions.openDetails('call');
    });
    const user = userEvent.setup();

    await user.type(screen.getByRole('textbox', { name: strings.tasks.owner }), 'Sam{Enter}');
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'SetTask',
      nodeId: 'call',
      task: { done: false, owner: 'Sam', dueDate: null },
    });

    fireEvent.change(screen.getByLabelText(strings.tasks.due), { target: { value: '2027-01-15' } });
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'SetTask',
      nodeId: 'call',
      task: { done: false, owner: 'Sam', dueDate: '2027-01-15' },
    });
  });
});

describe('history playback', () => {
  it('shows the map as it was at each step, and cannot change it meanwhile', async () => {
    const root = node('root', null, { label: 'Coffee bar' });
    const first = node('x', 'root', { label: 'First idea' });
    const later = { ...first, label: 'Better idea' };
    const operation = (seq: number, changes: MapNode[], before: MapNode[]): Operation => ({
      id: `op-${String(seq)}`,
      mapId: 'map',
      seq,
      type: seq === 1 ? 'AddNode' : 'UpdateNode',
      actor: alice,
      payload: { kind: 'DeleteNode', nodeId: 'x' },
      status: 'Accepted',
      runId: null,
      clientOpId: null,
      timestamp: '2026-12-15T10:00:00Z',
      changes: { nodes: changes, edges: [], proposedChanges: [], phase: null, outcome: null },
      before: { nodes: before, edges: [], proposedChanges: [], phase: null, outcome: null },
    });
    const { room } = await renderInRoom(
      <RouterProvider router={createMemoryRouter([{ path: '/', Component: Room }])} />,
      {
        map: { version: 2, nodes: [root, later] },
        api: {
          getOperations: () =>
            Promise.resolve({
              operations: [operation(1, [first], []), operation(2, [later], [first])],
              hasMore: false,
            }),
        },
      },
    );
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: strings.playback.open }));
    const slider = await screen.findByRole('slider', { name: strings.playback.slider });
    act(() => {
      room.actions.setPlayback({ isPlaying: false });
    });
    act(() => {
      room.actions.addChild(null);
    });
    expect(room.ui.getState().draft).toBeNull();

    fireEvent.change(slider, { target: { value: '0' } });
    expect(card('x')).toBeNull();
    fireEvent.change(slider, { target: { value: '1' } });
    expect(card('x')).toHaveTextContent('First idea');
    expect(screen.getByText(/Alice added this/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: strings.playback.close }));
    expect(card('x')).toHaveTextContent('Better idea');
    expect(room.ui.getState().playback).toBeNull();
  });
});

describe('branch colours', () => {
  it('can be switched off, and stay off', async () => {
    const { room } = await openRoom();
    const button = screen.getByRole('button', { name: strings.canvas.branchColors });
    expect(button).toHaveAttribute('aria-pressed', 'true');

    await userEvent.click(button);
    expect(room.ui.getState().branchColors).toBe(false);
    expect(localStorage.getItem('mindmap.branchColors')).toBe('off');
    localStorage.clear();
  });
});

describe('groups and extra parents', () => {
  const nodes = [
    node('root', null, { label: 'Coffee bar' }),
    node('guests', 'root', {
      label: 'Guests',
      groups: [{ id: 'g', label: 'Weekdays', color: 'Teal', nodeIds: ['commuters'] }],
    }),
    node('commuters', 'guests', { label: 'Commuters', order: 0 }),
    node('families', 'guests', { label: 'Families', order: 1 }),
    node('money', 'root', { label: 'Money', order: 1 }),
    node('subscription', 'money', { label: 'Subscription', extraParentIds: ['guests'] }),
  ];

  async function open(nodeId: string) {
    const opened = await renderInRoom(
      <RouterProvider router={createMemoryRouter([{ path: '/', Component: Room }])} />,
      { map: { nodes } },
    );
    act(() => {
      opened.room.actions.select(nodeId);
      opened.room.actions.openDetails(nodeId);
    });
    return opened;
  }

  it('changes the members, the name and the frame of a group in the details', async () => {
    const { submit } = await open('commuters');
    const user = userEvent.setup();

    expect(screen.getByRole('checkbox', { name: 'Commuters' })).toBeDisabled();
    await user.click(screen.getByRole('checkbox', { name: 'Families' }));
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'SetGroup',
      parentId: 'guests',
      groupId: 'g',
      label: 'Weekdays',
      color: 'Teal',
      nodeIds: ['commuters', 'families'],
    });

    const name = screen.getByRole('textbox', { name: strings.groups.name });
    await user.clear(name);
    await user.type(name, 'Every day{Enter}');
    expect(submit).toHaveBeenLastCalledWith(expect.objectContaining({ label: 'Every day' }));

    await user.click(screen.getByRole('button', { name: strings.groups.remove }));
    expect(submit).toHaveBeenLastCalledWith({
      kind: 'DeleteGroup',
      parentId: 'guests',
      groupId: 'g',
    });
  });

  it('starts a group from a node that is in none', async () => {
    const { submit } = await open('families');

    await userEvent.click(screen.getByRole('button', { name: strings.groups.make }));

    expect(submit).toHaveBeenLastCalledWith(
      expect.objectContaining({ kind: 'SetGroup', parentId: 'guests', nodeIds: ['families'] }),
    );
  });

  it('lists the other places of a node, which can be taken away', async () => {
    const { submit } = await open('subscription');

    await userEvent.click(screen.getByRole('button', { name: strings.alsoUnder.remove('Guests') }));

    expect(submit).toHaveBeenLastCalledWith({
      kind: 'RemoveParent',
      nodeId: 'subscription',
      parentId: 'guests',
    });
  });

  it('shows a node in the outline under its other parent too, which opens the node itself', async () => {
    const { room } = await open('root');
    const outline = screen.getByRole('tree', { name: strings.left.outline });

    const also = within(outline).getByTitle(strings.alsoUnder.outline('Subscription'));
    await userEvent.click(also);

    expect(room.ui.getState().selectedNodeId).toBe('subscription');
    expect(within(outline).getAllByText('Weekdays').length).toBeGreaterThan(0);
  });
});
