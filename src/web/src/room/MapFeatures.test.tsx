import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import type { MapRole } from '../map/types';
import { strings } from '../strings';
import { ghost, link, node } from '../test/mapFixture';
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
