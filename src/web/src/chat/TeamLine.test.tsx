import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { Actor, TeamStatus } from '../map/types';
import { strings } from '../strings';
import { bob, critic, ghost, node } from '../test/mapFixture';
import { idleTeam, message, renderInRoom, settings } from '../test/testRoom';
import { ChatPanel } from './ChatPanel';

const explorer: Actor = { kind: 'Agent', id: 'explorer', displayName: 'Explorer' };
const question = message('q', {
  author: critic,
  content: 'Two things.',
  questions: [
    { text: 'Who?', options: [] },
    { text: 'When?', options: [] },
  ],
});
const hand = message('h', { author: explorer, kind: 'HandRaise', content: 'One idea.' });
const map = { nodes: [node('root', null), ghost('Rent', 'root')] };

describe('whose turn it is', () => {
  it('shows what the agents are doing, until they are ready', async () => {
    const { events } = await renderInRoom(<ChatPanel />, { map });
    const tell = (team: Partial<TeamStatus>) => {
      act(() => {
        events().onTeam({ ...idleTeam, ...team });
      });
    };

    tell({ activity: 'Waiting' });
    expect(screen.getByText(strings.team.waiting)).toBeInTheDocument();
    act(() => {
      events().onPresence({
        mapId: 'map',
        presenceId: 'p',
        userId: bob.id,
        displayName: bob.displayName,
        isOnline: true,
        isTyping: true,
      });
    });
    expect(screen.getByText(strings.team.waitingForTyping)).toBeInTheDocument();

    tell({ activity: 'Choosing' });
    expect(screen.getByText(strings.team.choosing)).toBeInTheDocument();

    tell({ activity: 'Working', speaker: explorer, next: [critic] });
    expect(screen.getByText('Explorer is working, then Critic')).toBeInTheDocument();
    expect(screen.queryByText(strings.team.yourTurn)).not.toBeInTheDocument();

    tell({});
    expect(screen.getByText(strings.team.yourTurn)).toBeInTheDocument();

    act(() => {
      events().onStatus('reconnecting');
    });
    expect(screen.getByText(strings.team.yourTurn)).toBeInTheDocument();
  });

  it('brings people to what waits for them', async () => {
    const { room } = await renderInRoom(<ChatPanel />, { map, messages: [question, hand] });

    await userEvent.click(screen.getByRole('button', { name: '2 questions' }));
    expect(room.ui.getState().messageToShow).toBe('q');
    await userEvent.click(screen.getByRole('button', { name: '1 raised hand' }));
    expect(room.ui.getState().messageToShow).toBe('h');
    await userEvent.click(screen.getByRole('button', { name: '1 suggestion' }));
    expect(room.ui.getState().rightTab).toBe('suggestions');
  });

  it('says so when nobody had to answer', async () => {
    const { events } = await renderInRoom(<ChatPanel />);
    expect(screen.getByText(strings.team.free)).toBeInTheDocument();

    act(() => {
      events().onTeam({ ...idleTeam, hasNothingToAdd: true });
    });

    expect(screen.getByText(strings.team.nothingToAdd)).toBeInTheDocument();
  });

  it('asks nothing of a viewer', async () => {
    await renderInRoom(<ChatPanel />, { map, messages: [question], role: 'Viewer' });

    expect(screen.getByText(strings.team.ready)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: strings.phaseCheck.button }));
    expect(screen.getByText('1 suggestion still to review')).toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: strings.room.goToPhase('Diverge') }),
    ).not.toBeInTheDocument();
  });

  it('keeps the latest news when it arrives before the answer to joining', async () => {
    const { events, room } = await renderInRoom(<ChatPanel />);
    const working: TeamStatus = { ...idleTeam, activity: 'Working', speaker: explorer };
    act(() => {
      events().onStatus('reconnecting');
      events().onTeam(idleTeam);
      events().onStatus('connected');
      events().onJoined({
        mapId: 'map',
        version: 0,
        myRole: 'Owner',
        presenceId: 'me',
        present: [],
        writing: null,
        team: working,
        settings: { ...settings, webResearchEnabled: true },
        usage: { mapId: 'map', mapCost: 0, currency: 'EUR' },
        run: null,
      });
    });

    expect(room.live.getState().team).toEqual(idleTeam);
    expect(room.live.getState().settings.webResearchEnabled).toBe(true);
  });
});

describe('the next phase', () => {
  it('is always one click away, also when not everything is done', async () => {
    const { submit } = await renderInRoom(<ChatPanel />, { map, messages: [question] });

    await userEvent.click(screen.getByRole('button', { name: strings.phaseCheck.button }));
    expect(screen.getByText('2 questions still open')).toBeInTheDocument();
    expect(screen.getAllByLabelText(strings.phaseCheck.open)).toHaveLength(3);

    await userEvent.click(screen.getByRole('button', { name: strings.room.goToPhase('Diverge') }));

    expect(submit.mock.calls).toEqual([[{ kind: 'SetPhase', phase: 'Diverge' }]]);
  });

  it('is not there at the end', async () => {
    await renderInRoom(<ChatPanel />, { map: { phase: 'Shape' } });

    await userEvent.click(screen.getByRole('button', { name: strings.phaseCheck.lastButton }));

    expect(screen.getByText(strings.phaseCheck.lastHint)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Go to/ })).not.toBeInTheDocument();
  });
});
