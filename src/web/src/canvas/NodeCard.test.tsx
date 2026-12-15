import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { layoutMap } from '../map/layoutMap';
import { nodeTypes, type MapNode } from '../map/types';
import { noFilters } from '../room/uiStore';
import { strings } from '../strings';
import { critic, ghost, mapWith, node, proposal } from '../test/mapFixture';
import { message, renderInRoom } from '../test/testRoom';
import { NodeCard } from './NodeCard';
import { describeNodes } from './nodeData';

const collapsed = new Set<string>();
const explanation = message('explanation', { linkedNodeIds: ['a'] });

async function renderNode(item: MapNode, others: readonly MapNode[] = [], role?: 'Viewer') {
  const nodes = [item, ...others];
  const proposedChanges = [proposal('change', { kind: 'DeleteNode', nodeId: 'a' })];
  const state = mapWith(nodes, { proposedChanges });
  const layout = layoutMap(state, { sizes: new Map(), collapsed, focusId: null });
  const data = describeNodes(state, layout, collapsed, noFilters, [explanation]).get(item.id);
  if (!data) {
    throw new Error('The node is not on the map.');
  }
  const opened = await renderInRoom(<NodeCard data={data} />, {
    map: { nodes: [node('root', null), ...nodes], proposedChanges },
    messages: [explanation],
    ...(role && { role }),
  });
  const card = document.querySelector(`[data-node="${item.id}"]`);
  return { ...opened, card };
}

describe('NodeCard', () => {
  it.each(nodeTypes.filter((type) => type !== 'Action'))(
    'shows the type %s with an icon that has a name',
    async (type) => {
      const { card } = await renderNode(node('a', 'root', { label: 'Opening hours', type }));

      expect(screen.getByRole('img', { name: strings.nodeTypes[type] })).toBeInTheDocument();
      expect(screen.getByText('Opening hours')).toBeInTheDocument();
      expect(card).toHaveAttribute('data-status', 'Accepted');
      expect(screen.queryByRole('button', { name: strings.canvas.accept })).not.toBeInTheDocument();
    },
  );

  it('shows an action as a task that can be ticked off', async () => {
    const task = { done: false, owner: 'Sam', dueDate: '2000-01-15' };
    const { submit } = await renderNode(node('a', 'root', { label: 'Call', type: 'Action', task }));
    const box = screen.getByRole('checkbox', { name: strings.tasks.doneLabel('Call') });

    expect(box).not.toBeChecked();
    expect(screen.getByText(/^Sam/)).toBeInTheDocument();
    expect(screen.getByText(/^Late:/)).toBeInTheDocument();

    await userEvent.click(box);
    expect(submit).toHaveBeenCalledWith({
      kind: 'SetTask',
      nodeId: 'a',
      task: { ...task, done: true },
    });
  });

  it('shows how many actions below a node are done', async () => {
    await renderNode(node('a', 'root', { label: 'Plan' }), [
      node('a1', 'a', { type: 'Action', task: { done: true, owner: null, dueDate: null } }),
      node('a2', 'a', { type: 'Action' }),
    ]);

    expect(
      screen.getByRole('progressbar', { name: strings.tasks.progress(1, 2) }),
    ).toBeInTheDocument();
  });

  it('lets a viewer see a task but not tick it off', async () => {
    await renderNode(node('a', 'root', { label: 'Call', type: 'Action' }), [], 'Viewer');

    expect(screen.getByRole('checkbox', { name: strings.tasks.doneLabel('Call') })).toBeDisabled();
  });

  it('shows a suggestion as a ghost with its agent and three choices', async () => {
    const { card, submit, room } = await renderNode(ghost('g', 'root'));
    const user = userEvent.setup();

    expect(card).toHaveAttribute('data-status', 'Proposed');
    expect(screen.getByTitle(strings.canvas.suggestedBy(critic.displayName))).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: strings.canvas.edit }));
    expect(room.ui.getState().editingNodeId).toBe('g');
    await user.keyboard('Better{Enter}');

    expect(submit.mock.calls.map(([payload]) => payload)).toEqual([
      { kind: 'UpdateNode', nodeId: 'g', label: 'Better' },
      { kind: 'AcceptSuggestion', suggestionId: 'g' },
    ]);
  });

  it.each([
    { label: strings.canvas.accept, kind: 'AcceptSuggestion' },
    { label: strings.canvas.reject, kind: 'RejectSuggestion' },
  ])('$label decides about a suggestion', async ({ label, kind }) => {
    const { submit } = await renderNode(ghost('g', 'root'));

    await userEvent.click(screen.getByRole('button', { name: label }));

    expect(submit).toHaveBeenCalledWith({ kind, suggestionId: 'g' });
  });

  it('gives a viewer nothing to change', async () => {
    const { room } = await renderNode(ghost('g', 'root'), [], 'Viewer');

    expect(screen.queryByRole('button', { name: strings.canvas.accept })).not.toBeInTheDocument();
    await userEvent.dblClick(screen.getByText('g'));
    expect(room.ui.getState().editingNodeId).toBeNull();
  });

  it('counts sources, risks, messages and proposed changes', async () => {
    const source = {
      kind: 'Web' as const,
      documentId: 'd',
      title: 'Report',
      location: null,
      snippet: null,
      url: 'https://example.com',
    };
    const { room } = await renderNode(node('a', 'root', { sources: [source, source] }), [
      node('b', 'a'),
      node('c', 'b', { type: 'Risk' }),
    ]);

    expect(screen.getByRole('button', { name: strings.canvas.sources(2) })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: strings.canvas.risks(1) })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: strings.canvas.changes(1) })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: strings.canvas.messages(1) }));
    expect(room.ui.getState()).toMatchObject({
      rightTab: 'chat',
      messageToShow: 'explanation',
    });
  });

  it('shows the look that somebody chose', async () => {
    const { card } = await renderNode(
      node('a', 'root', {
        label: 'Opening',
        style: { color: 'Green', icon: 'Rocket', shape: 'Pill' },
      }),
    );

    expect(card).toHaveAttribute('data-color', 'Green');
    expect(card).toHaveAttribute('data-shape', 'Pill');
    expect(
      screen.getByRole('img', { name: strings.look.iconLabel(strings.look.icons.Rocket) }),
    ).toBeInTheDocument();
    // The type stays visible next to the chosen icon.
    expect(screen.getByRole('img', { name: strings.nodeTypes.Idea })).toBeInTheDocument();
  });

  it('shows only what this person chose, and everything when the node is selected', async () => {
    const item = node('a', 'root', {
      label: 'Opening',
      priority: 'High',
      tags: ['money'],
      body: '**Before** the summer',
    });
    const { room } = await renderNode(item);
    expect(screen.getByText(strings.priorities.High)).toBeInTheDocument();
    expect(screen.queryByText('Before the summer')).not.toBeInTheDocument();

    room.actions.setNodeInfo(new Set(['notes']));
    expect(await screen.findByText('Before the summer')).toBeInTheDocument();
    expect(screen.queryByText(strings.priorities.High)).not.toBeInTheDocument();
    expect(screen.queryByText('money')).not.toBeInTheDocument();
    expect(screen.queryByRole('img', { name: strings.nodeTypes.Idea })).not.toBeInTheDocument();

    room.actions.select('a');
    expect(await screen.findByText(strings.priorities.High)).toBeInTheDocument();
    expect(screen.getByText('money')).toBeInTheDocument();
  });

  it('shows the first line of the notes, all of them, or none', async () => {
    const { room } = await renderNode(
      node('a', 'root', { body: 'Before the summer\n\n- with **money**' }),
    );

    room.actions.setNotes('short');
    expect(await screen.findByText('Before the summer')).toBeInTheDocument();

    room.actions.setNotes('full');
    expect(
      await screen.findByText(
        (_, element) => element?.textContent === 'Before the summer\nwith money',
      ),
    ).toBeInTheDocument();

    room.actions.setNotes('off');
    await waitFor(() => {
      expect(screen.queryByText(/Before the summer/)).not.toBeInTheDocument();
    });
    expect(room.ui.getState().nodeInfo.has('notes')).toBe(false);
  });

  it('cancels with Escape', async () => {
    const { submit, room } = await renderNode(node('a', 'root'));
    const user = userEvent.setup();

    await user.dblClick(screen.getByText('a'));
    await user.keyboard('Something else{Escape}');

    expect(submit).not.toHaveBeenCalled();
    expect(room.ui.getState().editingNodeId).toBeNull();
    expect(screen.getByText('a')).toBeInTheDocument();
  });
});
