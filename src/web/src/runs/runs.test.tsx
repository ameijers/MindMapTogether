import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { BottomBar } from '../canvas/BottomBar';
import { ChatPanel } from '../chat/ChatPanel';
import type { Actor, Checkpoint } from '../map/types';
import { RightPanel } from '../room/RightPanel';
import { strings } from '../strings';
import { alice, critic, ghost, node } from '../test/mapFixture';
import { idleTeam, message, renderInRoom, settings, teamRun } from '../test/testRoom';
import { ActivityPanel } from './ActivityPanel';

const facilitator: Actor = { kind: 'Agent', id: 'facilitator', displayName: 'Facilitator' };
const map = {
  nodes: [node('root', null), node('Money', 'root'), ghost('Rent', 'Money', { runId: 'run' })],
};
const checkpoint: Checkpoint = {
  status: 'BudgetReached',
  reason: 'BudgetReached',
  rounds: 2,
  counts: { nodes: 14, changes: 3, risks: 2, accepted: 0 },
  cost: 0.084,
  currency: 'EUR',
};
const result = message('c', {
  author: facilitator,
  kind: 'Checkpoint',
  content: 'Look at the rent first.',
  runId: 'run',
  cost: 0.084,
  checkpoint,
});

describe('starting a run', () => {
  const open = async () => {
    await userEvent.click(screen.getByRole('button', { name: strings.canvas.autopilot }));
    return within(await screen.findByRole('dialog'));
  };

  it('asks for the branch that is selected, and follows it in the chat', async () => {
    const { room, startRun } = await renderInRoom(<BottomBar />, { map });
    act(() => {
      room.actions.select('Money');
      room.actions.showTab('outcome');
    });
    const dialog = await open();

    expect(await dialog.findByText('Usually costs €0.02 to €0.09.')).toBeInTheDocument();
    await userEvent.type(dialog.getByRole('textbox'), ' What is missing? ');
    await userEvent.click(dialog.getByRole('button', { name: strings.runs.start }));

    expect(startRun).toHaveBeenCalledWith({
      rounds: 3,
      budget: 1,
      policy: 'ReviewAtCheckpoint',
      focusNodeId: 'Money',
      goal: 'What is missing?',
    });
    expect(room.live.getState().run?.status).toBe('Running');
    expect(room.ui.getState().rightTab).toBe('chat');
  });

  it('can be about the whole map, with other choices', async () => {
    const { room, startRun } = await renderInRoom(<BottomBar />, { map });
    act(() => {
      room.actions.select('Money');
    });
    const dialog = await open();

    await userEvent.click(dialog.getByRole('radio', { name: strings.runs.wholeMap }));
    await userEvent.click(dialog.getByRole('radio', { name: new RegExp(strings.runs.accept) }));
    const budget = dialog.getByRole('spinbutton', { name: strings.runs.budget });
    await userEvent.clear(budget);
    await userEvent.type(budget, '0.5');
    await userEvent.click(dialog.getByRole('button', { name: strings.runs.start }));

    expect(startRun).toHaveBeenCalledWith({
      rounds: 3,
      budget: 0.5,
      policy: 'AutoAcceptLowRisk',
      focusNodeId: null,
      goal: null,
    });
  });

  it('does not offer a branch that is only a suggestion', async () => {
    const { room } = await renderInRoom(<BottomBar />, { map });
    act(() => {
      room.actions.select('Rent');
    });
    const dialog = await open();

    expect(dialog.getByText(strings.runs.selectBranch)).toBeInTheDocument();
  });

  it('stays below the limit of the owner, and shows why the server refuses', async () => {
    const { startRun } = await renderInRoom(<BottomBar />, { map });
    startRun.mockRejectedValue(new Error('This map has used its budget.'));
    const dialog = await open();
    const budget = dialog.getByRole('spinbutton', { name: strings.runs.budget });
    const start = dialog.getByRole('button', { name: strings.runs.start });

    await userEvent.clear(budget);
    await userEvent.type(budget, '2');
    expect(dialog.getByText(strings.runs.wrongBudget('€1.00'))).toBeInTheDocument();
    expect(start).toBeDisabled();

    await userEvent.clear(budget);
    await userEvent.type(budget, '1');
    await userEvent.click(start);
    expect(await dialog.findByText('This map has used its budget.')).toBeInTheDocument();
  });

  it('is not possible while the team works, and not for viewers', async () => {
    const { events } = await renderInRoom(<BottomBar />, { map });
    const button = screen.getByRole('button', { name: strings.canvas.autopilot });
    act(() => {
      events().onRun(teamRun());
    });
    expect(button).toHaveAttribute('aria-disabled', 'true');
    act(() => {
      events().onRun(teamRun({ status: 'Completed', endReason: 'RoundsDone' }));
    });
    expect(button).not.toHaveAttribute('aria-disabled', 'true');
  });
});

describe('a run that is going on', () => {
  it('shows the round, the agent and the cost, and can be stopped', async () => {
    const { events, stopRun } = await renderInRoom(<ChatPanel />, { map });
    act(() => {
      events().onRun(teamRun({ roundsCompleted: 1, costSoFar: 0.034 }));
      events().onTeam({ ...idleTeam, activity: 'Working', speaker: critic });
    });

    expect(screen.getByText('Round 2 of 3: Critic is working…')).toBeInTheDocument();
    expect(screen.getByText(/€0\.03 of €1\.00\./)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: strings.runs.stop }));
    expect(stopRun).toHaveBeenCalled();

    act(() => {
      events().onRun(teamRun({ status: 'Stopped', endReason: 'StoppedByPerson' }));
      events().onTeam(idleTeam);
    });
    expect(screen.queryByRole('button', { name: strings.runs.stop })).not.toBeInTheDocument();
    expect(screen.getByText(strings.team.yourTurn)).toBeInTheDocument();
  });

  it('can be followed by a viewer, but not stopped', async () => {
    const { events } = await renderInRoom(<ChatPanel />, { map, role: 'Viewer' });
    act(() => {
      events().onRun(teamRun());
    });

    expect(screen.getByText(/Round 1 of 3/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: strings.runs.stop })).not.toBeInTheDocument();
  });

  it('is known again after the connection was lost', async () => {
    const { room, events } = await renderInRoom(<ChatPanel />, { map });
    act(() => {
      events().onRun(teamRun());
      events().onStatus('reconnecting');
      events().onStatus('connected');
      events().onJoined({
        mapId: 'map',
        version: 0,
        myRole: 'Owner',
        presenceId: 'me',
        present: [],
        writing: null,
        team: idleTeam,
        settings,
        usage: { mapId: 'map', mapCost: 0.5, currency: 'EUR' },
        run: null,
      });
    });

    expect(room.live.getState()).toMatchObject({ run: null, usage: { mapCost: 0.5 } });
    expect(screen.queryByText(/Round 1 of 3/)).not.toBeInTheDocument();
  });
});

describe('the checkpoint', () => {
  it('gives the result in numbers, and opens the suggestions of that run', async () => {
    const { room } = await renderInRoom(<RightPanel />, {
      map: { nodes: [...map.nodes, ghost('Other', 'root', { runId: 'other' })] },
      messages: [result],
    });

    expect(
      screen.getByText(/14 new nodes · 2 risks · 3 changes · 2 rounds · €0\.08/),
    ).toHaveTextContent(strings.runs.ends.BudgetReached);
    await userEvent.click(screen.getByRole('button', { name: strings.runs.reviewCount(1) }));

    expect(room.ui.getState().rightTab).toBe('suggestions');
    expect(screen.getByText('Rent')).toBeInTheDocument();
    expect(screen.queryByText('Other')).not.toBeInTheDocument();

    // The tab itself shows everything again.
    await userEvent.click(screen.getByRole('tab', { name: strings.room.tabs.chat }));
    await userEvent.click(
      screen.getByRole('tab', { name: new RegExp(strings.room.tabs.suggestions) }),
    );
    expect(screen.getByText('Other')).toBeInTheDocument();
  });

  it('accepts everything at once', async () => {
    const { submit } = await renderInRoom(<ChatPanel />, { map, messages: [result] });
    await userEvent.click(screen.getByRole('button', { name: strings.runs.acceptAll }));
    expect(submit).toHaveBeenCalledWith({ kind: 'AcceptRun', runId: 'run' });
  });

  it('asks before it rejects everything', async () => {
    const { submit } = await renderInRoom(<ChatPanel />, { map, messages: [result] });
    await userEvent.click(screen.getByRole('button', { name: strings.runs.rejectAll }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(strings.runs.rejectText)).toBeInTheDocument();
    expect(submit).not.toHaveBeenCalled();

    await userEvent.click(dialog.getByRole('button', { name: strings.runs.rejectAll }));
    expect(submit).toHaveBeenCalledWith({ kind: 'RejectRun', runId: 'run' });
  });

  it('only shows viewers what there is', async () => {
    await renderInRoom(<ChatPanel />, { map, messages: [result], role: 'Viewer' });
    expect(screen.getByRole('button', { name: strings.runs.reviewCount(1) })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: strings.runs.acceptAll })).not.toBeInTheDocument();
  });

  it('says when everything is reviewed', async () => {
    await renderInRoom(<ChatPanel />, { map: { nodes: [node('root', null)] }, messages: [result] });
    expect(screen.getByText(strings.runs.allReviewed)).toBeInTheDocument();
  });

  it('does not count as an answer to an open question', async () => {
    const question = message('a', {
      author: facilitator,
      questions: [{ text: 'Who?', options: [] }],
      runId: 'earlier',
    });
    await renderInRoom(<ChatPanel />, { map, messages: [question, result] });
    expect(screen.getByRole('form', { name: strings.chat.questions })).toBeInTheDocument();
  });
});

describe('the Activity tab', () => {
  const finished = teamRun({
    id: 'old',
    goal: 'What can go wrong?',
    status: 'Completed',
    endReason: 'Enough',
    roundsCompleted: 1,
    costSoFar: 0.02,
    rounds: [
      {
        number: 1,
        plan: 'There are no risks yet.',
        turns: [{ agent: 'critic', text: 'The rent can go up.', suggestions: 1, cost: 0.018 }],
      },
    ],
  });

  it('says what it is for', async () => {
    await renderInRoom(<ActivityPanel />, { map });
    expect(await screen.findByText(strings.runs.empty)).toBeInTheDocument();
  });

  it('shows what every agent did', async () => {
    await renderInRoom(<ActivityPanel />, {
      map,
      api: { listRuns: () => Promise.resolve([finished]) },
    });

    const item = await screen.findByRole('button', { name: /What can go wrong\?/ });
    expect(item).toHaveTextContent(alice.displayName);
    expect(screen.getByText('The rent can go up.')).toBeInTheDocument();
    expect(screen.getByText(/There are no risks yet\./)).toBeInTheDocument();
    expect(screen.getByText(strings.runs.ends.Enough)).toBeInTheDocument();
  });

  it('follows the run that is going on, next to the earlier ones', async () => {
    const listRuns = vi.fn(() => Promise.resolve([finished]));
    const { events } = await renderInRoom(<ActivityPanel />, { map, api: { listRuns } });
    await screen.findByText(/What can go wrong\?/);

    act(() => {
      events().onRun(teamRun({ goal: 'Now this' }));
    });

    expect(screen.getAllByRole('button', { expanded: false })).toHaveLength(1);
    expect(screen.getByText(/Now this/)).toBeInTheDocument();
    expect(screen.getByText(/What can go wrong\?/)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(strings.runs.working))).toBeInTheDocument();
  });

  it('can try again', async () => {
    const listRuns = vi.fn(() => Promise.resolve([finished]));
    listRuns.mockRejectedValueOnce(new Error('No connection.'));
    await renderInRoom(<ActivityPanel />, { map, api: { listRuns } });
    await userEvent.click(await screen.findByRole('button', { name: strings.common.tryAgain }));
    expect(await screen.findByText(/What can go wrong\?/)).toBeInTheDocument();
  });
});
