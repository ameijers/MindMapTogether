import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import type { MapRole, Operation } from '../map/types';
import { strings } from '../strings';
import { alice, ghost, node, nodeAdded } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { backAgainTime } from './ConnectionBanner';
import { Room } from './Room';

const history: Operation[] = [
  nodeAdded(1, node('a', 'root')),
  {
    ...nodeAdded(2, node('b', 'root')),
    type: 'SetPriority',
    actor: alice,
    payload: { kind: 'SetPriority', nodeId: 'b', priority: 'Low' },
  },
];

function openRoom(role: MapRole = 'Owner') {
  const router = createMemoryRouter([{ path: '/', Component: Room }]);
  return renderInRoom(<RouterProvider router={router} />, {
    map: {
      version: 2,
      phase: 'Diverge',
      nodes: [
        node('root', null, { label: 'Coffee bar' }),
        node('a', 'root', { body: 'More about a' }),
        node('b', 'root', { order: 1 }),
        ghost('g', 'root', { order: 2 }),
      ],
    },
    api: {
      getOperations: (_, since) =>
        Promise.resolve({
          operations: history.filter((operation) => operation.seq > since),
          hasMore: false,
        }),
    },
    role,
  });
}

const canvas = () => screen.getByRole('application', { name: strings.canvas.label });
const card = (id: string) => document.querySelector(`[data-node="${id}"]`);

describe('Room', () => {
  it('shows the map on the canvas and in the outline', async () => {
    await openRoom();

    expect(canvas().querySelectorAll('[data-node]')).toHaveLength(4);
    expect(screen.getAllByRole('treeitem')).toHaveLength(4);
    expect(
      screen.getByRole('button', { name: strings.room.phaseOf('Diverge', 2) }),
    ).toHaveAttribute('aria-current', 'step');
    expect(
      within(screen.getByRole('navigation', { name: strings.room.phase })).getByText(
        strings.phases.Diverge.goal,
      ),
    ).toBeVisible();
    expect(screen.getAllByLabelText(strings.room.suggestionCount(1))).not.toHaveLength(0);
  });

  it('adds nodes with the keyboard alone', async () => {
    const { submit } = await openRoom();
    const user = userEvent.setup();
    canvas().focus();

    await user.keyboard('{ArrowRight}{Tab}First idea{Tab}Below it{Enter}');

    const [first, second] = submit.mock.calls.map(([payload]) => payload);
    expect(first).toMatchObject({ kind: 'AddNode', parentId: 'root', label: 'First idea' });
    expect(second).toMatchObject({
      kind: 'AddNode',
      parentId: first?.kind === 'AddNode' ? first.nodeId : '',
      label: 'Below it',
    });
    expect(within(canvas()).getByText('Below it')).toBeInTheDocument();
    // Ready for the next key.
    expect(canvas()).toHaveFocus();
  });

  it('goes to a node from the outline', async () => {
    const { room } = await openRoom();

    await userEvent.click(within(screen.getByRole('tree')).getByText('b'));

    expect(room.ui.getState().selectedNodeId).toBe('b');
  });

  it('shows and changes the details of a node', async () => {
    const { room, submit } = await openRoom();
    const user = userEvent.setup();
    act(() => {
      room.actions.select('a');
      room.actions.openDetails('a');
    });

    // Shown as Markdown first; Edit opens the text.
    expect(screen.getByText('More about a')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: strings.details.editText }));
    const text = screen.getByRole('textbox', { name: strings.details.text });
    expect(text).toHaveValue('More about a');
    await user.clear(text);
    await user.type(text, 'Shorter');
    await user.tab();
    expect(submit).toHaveBeenLastCalledWith({ kind: 'UpdateNode', nodeId: 'a', body: 'Shorter' });

    // Only what happened to this node.
    expect(await screen.findByText(`Bob ${strings.history.AddNode}`)).toBeInTheDocument();
    expect(screen.queryByText(`Alice ${strings.history.SetPriority}`)).not.toBeInTheDocument();
  });

  it('shows one branch in focus mode', async () => {
    const { room } = await openRoom();
    act(() => {
      room.actions.select('a');
    });

    await userEvent.click(screen.getByRole('button', { name: strings.canvas.focus }));
    expect(card('a')).toBeInTheDocument();
    await act(() => new Promise((resolve) => setTimeout(resolve, 300)));
    expect(card('b')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: strings.canvas.leaveFocus }));
    await act(() => new Promise((resolve) => setTimeout(resolve, 300)));
    expect(card('b')).toBeInTheDocument();
  });

  it('gives a viewer nothing to change, but does let them chat', async () => {
    const { submit } = await openRoom('Viewer');

    expect(screen.getByText(strings.room.viewer)).toBeInTheDocument();
    for (const name of [strings.canvas.addNode, strings.canvas.undo, strings.canvas.accept]) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
    }
    await userEvent.click(screen.getByRole('button', { name: strings.room.phaseOf('Seed', 1) }));
    expect(submit).not.toHaveBeenCalled();
    expect(screen.getByRole('textbox', { name: strings.chat.placeholder })).toBeEnabled();
  });

  it('tells screen readers that the connection is lost, and that it is back', async () => {
    const { events } = await openRoom();
    // Fluent's announcer sets innerText, which jsdom keeps apart from the text content.
    const announced = () =>
      [...document.querySelectorAll<HTMLElement>('[aria-live] span')]
        .map((span) => span.innerText)
        .join(' ');

    act(() => {
      events().onStatus('reconnecting');
    });
    await waitFor(() => {
      expect(announced()).toContain(strings.room.status.reconnecting);
    });

    act(() => {
      events().onStatus('connected');
    });
    expect(
      screen.getByText(strings.room.status.back, { selector: '.fui-MessageBarBody' }),
    ).toBeInTheDocument();
    await waitFor(() => {
      expect(announced()).toContain(strings.room.status.back);
    });
    await waitFor(
      () => {
        expect(screen.queryByText(strings.room.status.back)).not.toBeInTheDocument();
      },
      { timeout: backAgainTime + 1000 },
    );
  });

  it('says what is wrong with the connection, and why a change was refused', async () => {
    const { events, room } = await openRoom();

    act(() => {
      events().onStatus('reconnecting');
    });
    expect(
      screen.getByText(strings.room.status.reconnecting, { selector: '.fui-MessageBarBody' }),
    ).toBeInTheDocument();

    act(() => {
      events().onStatus('signedOut');
    });
    expect(screen.getByRole('button', { name: strings.signIn.signIn })).toBeInTheDocument();

    act(() => {
      room.actions.setPriority('a', 'High');
      events().onRejected({
        mapId: 'map',
        clientOpId: room.map.getState().pending[0]?.clientOpId ?? null,
        reason: 'NotFound',
        message: 'This node has been deleted.',
      });
    });
    expect(
      await screen.findByText(strings.room.rejected('This node has been deleted.')),
    ).toBeInTheDocument();
  });
});
