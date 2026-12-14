import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { strings } from '../strings';
import { openSuggestions } from '../suggestions/suggestions';
import { mapWith, proposal } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { PhaseSuggestion } from './PhaseSuggestion';

const proposedChanges = [
  proposal('early', { kind: 'SetPhase', phase: 'Diverge' }, 1),
  proposal('late', { kind: 'SetPhase', phase: 'Converge' }, 2),
];

describe('PhaseSuggestion', () => {
  it('goes to the latest suggested phase, and then there is nothing left to decide', async () => {
    const { submit, room } = await renderInRoom(<PhaseSuggestion />, { map: { proposedChanges } });
    expect(screen.getByText(/The Critic suggests the phase Converge/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: strings.room.goToPhase('Converge') }));

    expect(submit.mock.calls).toEqual([[{ kind: 'AcceptSuggestion', suggestionId: 'late' }]]);
    expect(room.map.getState().view?.phase).toBe('Converge');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('can wait', async () => {
    const { submit, room } = await renderInRoom(<PhaseSuggestion />, { map: { proposedChanges } });

    await userEvent.click(screen.getByRole('button', { name: strings.room.notNow }));

    expect(submit.mock.calls).toEqual([
      [{ kind: 'RejectSuggestion', suggestionId: 'early' }],
      [{ kind: 'RejectSuggestion', suggestionId: 'late' }],
    ]);
    expect(room.map.getState().view?.phase).toBe('Seed');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('lets a viewer read only', async () => {
    await renderInRoom(<PhaseSuggestion />, { map: { proposedChanges }, role: 'Viewer' });

    expect(screen.getByText(/Converge/)).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('is not one of the other suggestions, so that "accept all" leaves the phase alone', () => {
    expect(openSuggestions(mapWith([], { proposedChanges }))).toEqual([]);
  });
});
