import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { emptyOutcome } from '../map/outcome';
import type { Outcome, OutcomeItem, Snapshot } from '../map/types';
import { strings } from '../strings';
import { bob, node } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { OutcomePanel } from './OutcomePanel';

const text = strings.outcome;

const outcome: Outcome = {
  ...emptyOutcome('map', '2026-01-01T10:00:00Z'),
  summary: 'A bar at the bridge.',
  keyIdeas: [{ id: 'i1', text: 'Charge bikes', detail: 'Free', nodeId: 'a', editedBy: null }],
  decisions: [{ id: 'd1', text: 'Rent the kiosk', detail: null, nodeId: 'gone', editedBy: bob }],
  nextSteps: [
    {
      id: 's1',
      text: 'Call the bank',
      owner: 'Bob',
      dueDate: '2026-03-01',
      nodeId: null,
      editedBy: null,
    },
  ],
};

const map: Partial<Snapshot> = { nodes: [node('root', null), node('a', 'root')], outcome };

const section = (name: string) => screen.getByRole('region', { name });
const button = (name: string) => screen.getByRole('button', { name });

describe('OutcomePanel', () => {
  it('shows all parts, and what belongs to a person', async () => {
    await renderInRoom(<OutcomePanel />, { map });

    expect(section(text.summary)).toHaveTextContent('A bar at the bridge.');
    expect(section(text.sections.KeyIdeas)).toHaveTextContent('Charge bikesFree');
    expect(section(text.sections.Decisions)).toHaveTextContent('Edited by Bob');
    expect(section(text.sections.KeyIdeas)).not.toHaveTextContent('Edited by');
    expect(section(text.sections.OpenQuestions)).toHaveTextContent(text.nothing);
    expect(section(text.sections.NextSteps)).toHaveTextContent('Bob · due Mar 1, 2026');
  });

  it('ticks off a next step together with the action it comes from', async () => {
    const step: OutcomeItem = {
      id: 's2',
      text: 'Call the bank',
      owner: null,
      dueDate: null,
      nodeId: 'call',
      editedBy: null,
    };
    const { submit } = await renderInRoom(<OutcomePanel />, {
      map: {
        nodes: [node('root', null), node('call', 'root', { type: 'Action' })],
        outcome: { ...outcome, nextSteps: [step] },
      },
    });

    await userEvent.click(
      screen.getByRole('checkbox', { name: strings.tasks.doneLabel('Call the bank') }),
    );

    expect(submit).toHaveBeenCalledWith({
      kind: 'SetTask',
      nodeId: 'call',
      task: { done: true, owner: null, dueDate: null },
    });
    expect(screen.queryAllByRole('checkbox')).toHaveLength(1);
  });

  it('shows the node of an item as long as it is on the map', async () => {
    const { room } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.show('a')));

    expect(room.ui.getState().selectedNodeId).toBe('a');
    expect(
      within(section(text.sections.Decisions)).queryByRole('button', { name: /on the map/ }),
    ).not.toBeInTheDocument();
  });

  it('adds a next step with an owner and a date', async () => {
    const { submit } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.add.NextSteps));
    const form = within(screen.getByRole('form', { name: text.add.NextSteps }));
    expect(form.getByLabelText(text.fields.text)).toHaveFocus();
    await userEvent.type(form.getByLabelText(text.fields.text), ' Count cyclists ');
    await userEvent.type(form.getByLabelText(text.fields.owner), 'Alice');
    await userEvent.type(form.getByLabelText(text.fields.dueDate), '2026-02-01');
    await userEvent.click(form.getByRole('button', { name: strings.common.save }));

    expect(submit).toHaveBeenCalledWith({
      kind: 'SetOutcomeItem',
      section: 'NextSteps',
      itemId: expect.any(String) as string,
      text: 'Count cyclists',
      owner: 'Alice',
      dueDate: '2026-02-01',
    });
    expect(section(text.sections.NextSteps)).toHaveTextContent('Count cyclists');
    await waitFor(() => {
      expect(button(text.add.NextSteps)).toHaveFocus();
    });
  });

  it('does not save an item without text', async () => {
    const { submit } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.add.Decisions));
    await userEvent.click(button(strings.common.save));

    expect(submit).not.toHaveBeenCalled();
  });

  it('changes an item, which then belongs to this person', async () => {
    const { submit } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.edit('Charge bikes')));
    const box = screen.getByLabelText(text.fields.text);
    await userEvent.clear(box);
    await userEvent.type(box, 'Wash bikes');
    await userEvent.click(button(strings.common.save));

    expect(submit).toHaveBeenCalledWith({
      kind: 'SetOutcomeItem',
      section: 'KeyIdeas',
      itemId: 'i1',
      text: 'Wash bikes',
      detail: 'Free',
    });
    // At once, without waiting for the server, and still about the same node.
    expect(section(text.sections.KeyIdeas)).toHaveTextContent('Edited by Alice');
    expect(button(text.show('a'))).toBeInTheDocument();
    await waitFor(() => {
      expect(button(text.edit('Wash bikes'))).toHaveFocus();
    });
  });

  it('keeps what somebody types when the Builder takes the item out', async () => {
    const { submit, events } = await renderInRoom(<OutcomePanel />, { map });
    await userEvent.click(button(text.edit('Charge bikes')));
    await userEvent.type(screen.getByLabelText(text.fields.text), ' for free');

    act(() => {
      events().onOperation({
        id: 'op',
        mapId: 'map',
        seq: 1,
        type: 'UpdateOutcome',
        actor: { kind: 'Agent', id: 'builder', displayName: 'Builder' },
        payload: { kind: 'UpdateOutcome' },
        status: 'Accepted',
        runId: 'run',
        clientOpId: null,
        timestamp: '2026-01-01T11:00:00Z',
        changes: {
          nodes: [],
          edges: [],
          proposedChanges: [],
          phase: null,
          outcome: { ...outcome, keyIdeas: [] },
        },
      });
    });
    expect(screen.getByLabelText(text.fields.text)).toHaveValue('Charge bikes for free');
    await userEvent.click(button(strings.common.save));

    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({ itemId: 'i1', text: 'Charge bikes for free' }),
    );
    expect(section(text.sections.KeyIdeas)).toHaveTextContent('Charge bikes for free');
  });

  it('removes an item', async () => {
    const { submit } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.remove('Rent the kiosk')));

    expect(submit).toHaveBeenCalledWith({
      kind: 'RemoveOutcomeItem',
      section: 'Decisions',
      itemId: 'd1',
    });
    expect(screen.queryByText('Rent the kiosk')).not.toBeInTheDocument();
    expect(button(text.add.Decisions)).toHaveFocus();
  });

  it('changes the summary, and clearing it gives it back to the Builder', async () => {
    const { submit } = await renderInRoom(<OutcomePanel />, { map });

    await userEvent.click(button(text.editSummary));
    await userEvent.type(screen.getByRole('textbox', { name: text.summary }), ' Open in May.');
    await userEvent.click(button(strings.common.save));
    expect(section(text.summary)).toHaveTextContent(
      'A bar at the bridge. Open in May.Edited by Alice',
    );

    await userEvent.click(button(text.editSummary));
    await userEvent.clear(screen.getByRole('textbox', { name: text.summary }));
    await userEvent.click(button(strings.common.save));

    expect(submit).toHaveBeenLastCalledWith({ kind: 'UpdateOutcome', summary: '' });
    expect(section(text.summary)).not.toHaveTextContent('Edited by');
  });

  it('lets a viewer read only', async () => {
    await renderInRoom(<OutcomePanel />, { map, role: 'Viewer' });

    expect(screen.getAllByRole('button').map((item) => item.getAttribute('aria-label'))).toEqual([
      text.show('a'),
    ]);
  });

  it('explains an empty outcome', async () => {
    await renderInRoom(<OutcomePanel />);

    expect(screen.getByText(text.emptyHint)).toBeInTheDocument();
  });
});
