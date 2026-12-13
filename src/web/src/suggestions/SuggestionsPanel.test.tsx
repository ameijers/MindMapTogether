import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { Actor, Snapshot } from '../map/types';
import { strings } from '../strings';
import { ghost, link, node, proposal } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { SuggestionsPanel } from './SuggestionsPanel';

const explorer: Actor = { kind: 'Agent', id: 'explorer', displayName: 'Explorer' };

const map: Partial<Snapshot> = {
  nodes: [
    node('root', null),
    node('Money', 'root'),
    ghost('Rent', 'Money', { type: 'Risk' }),
    ghost('Season', 'Money', { order: 1 }),
    ghost('Terrace', 'root', { createdBy: explorer, runId: 'other' }),
  ],
  edges: [
    link('link', 'Money', 'root', {
      status: 'Proposed',
      createdBy: explorer,
      runId: 'other',
      relation: 'DependsOn',
    }),
  ],
  proposedChanges: [
    proposal('rename', { kind: 'UpdateNode', nodeId: 'Money', label: 'Costs' }),
    { ...proposal('done', { kind: 'DeleteNode', nodeId: 'Money' }), status: 'Rejected' },
  ],
};

const items = () => screen.getAllByTitle(strings.suggestions.show).map((item) => item.textContent);

async function choose(filter: string, option: RegExp) {
  await userEvent.click(screen.getByRole('combobox', { name: filter }));
  await userEvent.click(await screen.findByRole('option', { name: option }));
}

describe('SuggestionsPanel', () => {
  it('lists everything that is open in plain words', async () => {
    await renderInRoom(<SuggestionsPanel />, { map });

    expect(items()).toHaveLength(5);
    expect(screen.getByText('New risk under “Money”')).toBeInTheDocument();
    expect(screen.getByText('“Money” depends on “root”')).toBeInTheDocument();
    expect(screen.getByText('Rename “Money” to “Costs”')).toBeInTheDocument();
  });

  it('can be filtered by agent', async () => {
    await renderInRoom(<SuggestionsPanel />, { map });

    await choose(strings.suggestions.agent, /Explorer/);

    expect(items()).toHaveLength(2);
    expect(items()[0]).toContain('Terrace');
  });

  it('can be filtered by run', async () => {
    await renderInRoom(<SuggestionsPanel />, { map });

    await choose(strings.suggestions.run, /Critic/);

    expect(items()).toHaveLength(3);
    expect(screen.queryByText('Terrace')).not.toBeInTheDocument();
  });

  it('accepts or rejects one suggestion', async () => {
    const { submit } = await renderInRoom(<SuggestionsPanel />, { map });
    const rent = screen.getByText('Rent').closest('li');
    const rename = screen.getByText('Rename “Money” to “Costs”').closest('li');
    if (!rent || !rename) {
      throw new Error('A suggestion is missing.');
    }

    await userEvent.click(within(rent).getByRole('button', { name: strings.canvas.accept }));
    await userEvent.click(within(rename).getByRole('button', { name: strings.canvas.reject }));

    expect(submit.mock.calls.map(([payload]) => payload)).toEqual([
      { kind: 'AcceptSuggestion', suggestionId: 'Rent' },
      { kind: 'RejectSuggestion', suggestionId: 'rename' },
    ]);
    // Gone at once, without waiting for the server.
    expect(items()).toHaveLength(3);
  });

  it('accepts a whole run', async () => {
    const { submit } = await renderInRoom(<SuggestionsPanel />, { map });
    const run = screen.getByRole('region', { name: /Critic/ });

    await userEvent.click(within(run).getByRole('button', { name: strings.suggestions.acceptRun }));

    expect(submit).toHaveBeenCalledWith({ kind: 'AcceptRun', runId: 'run' });
  });

  it('shows on the map what a suggestion is about', async () => {
    const { room } = await renderInRoom(<SuggestionsPanel />, { map });

    await userEvent.hover(screen.getByText('Season'));
    expect([...room.ui.getState().highlighted]).toEqual(['Season']);
    await userEvent.click(screen.getByText('Season'));
    expect(room.ui.getState().selectedNodeId).toBe('Season');
  });

  it('lets a viewer read only', async () => {
    await renderInRoom(<SuggestionsPanel />, { map, role: 'Viewer' });

    expect(items()).toHaveLength(5);
    expect(screen.queryByRole('button', { name: strings.canvas.accept })).not.toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: strings.suggestions.acceptRun }),
    ).not.toBeInTheDocument();
  });

  it('says so when there is nothing to review', async () => {
    await renderInRoom(<SuggestionsPanel />);

    expect(screen.getByText(strings.suggestions.empty)).toBeInTheDocument();
  });
});
