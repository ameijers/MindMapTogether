import type { Actor, ChatMessage, RunEndReason, TeamRun } from '../map/types';
import { idle, team, type DemoStage } from './demoAgents';

interface DemoTurn {
  readonly agent: string;
  readonly text: string;
  readonly ideas: readonly string[];
  readonly cost: number;
}

const plans: readonly { readonly plan: string; readonly turns: readonly DemoTurn[] }[] = [
  {
    plan: 'There are few ideas about quiet days, so first more of them.',
    turns: [
      {
        agent: 'explorer',
        text: 'I added ways to earn something on days with **bad weather**.',
        ideas: [
          'Deliver coffee to offices near the bridge',
          'Winter workshop: repair your own bike',
        ],
        cost: 0.002,
      },
    ],
  },
  {
    plan: 'The new ideas need a check before people choose.',
    turns: [
      {
        agent: 'critic',
        text: 'Deliveries need a second person in the morning rush. That is when they would cost the most.',
        ideas: ['Who makes the coffee during a delivery?'],
        cost: 0.011,
      },
      {
        agent: 'structurer',
        text: 'I grouped what is about the season.',
        ideas: ['Earning money in winter'],
        cost: 0.002,
      },
    ],
  },
  {
    plan: 'There is enough to write a first proposal.',
    turns: [
      {
        agent: 'builder',
        text: 'I added a next step for a trial with deliveries to the outcome.',
        ideas: [],
        cost: 0.014,
      },
    ],
  },
];

const wait = (milliseconds: number) => new Promise((resolve) => setTimeout(resolve, milliseconds));

/** Lets the team of the demo work for a few rounds. */
export async function workTogether(
  stage: DemoStage,
  first: TeamRun,
  update: (run: TeamRun, cost: number) => void,
  isStopped: () => boolean,
): Promise<void> {
  let run = first;
  const change = (next: Partial<TeamRun>, cost = 0) => {
    run = { ...run, ...next, costSoFar: run.costSoFar + cost };
    update(run, cost);
  };
  const pause = async (milliseconds: number) => {
    for (let passed = 0; passed < milliseconds && !isStopped(); passed += 100) {
      await wait(100);
    }
    return !isStopped();
  };

  for (const { plan, turns } of plans.slice(0, run.roundsRequested)) {
    stage.tellTeam({ ...idle, activity: 'Choosing' });
    if (!(await pause(1_500))) {
      break;
    }
    const number = run.rounds.length + 1;
    change({ rounds: [...run.rounds, { number, plan, turns: [] }] }, 0.0003);
    for (const [index, turn] of turns.entries()) {
      const next = turns.slice(index + 1).map(({ agent }) => actorOf(agent));
      stage.tellTeam({ ...idle, activity: 'Working', speaker: actorOf(turn.agent), next });
      if (!(await pause(4_000))) {
        break;
      }
      turn.ideas.forEach((idea) =>
        stage.suggest(actorOf(turn.agent), idea, run.id, run.focusNodeId ?? undefined),
      );
      const { agent, text, ideas, cost } = turn;
      change(
        {
          counts: { ...run.counts, nodes: run.counts.nodes + ideas.length },
          rounds: run.rounds.map((round) =>
            round.number === number
              ? {
                  ...round,
                  turns: [...round.turns, { agent, text, suggestions: ideas.length, cost }],
                }
              : round,
          ),
        },
        cost,
      );
    }
    if (isStopped()) {
      break;
    }
    change({ roundsCompleted: number });
  }

  const hasStopped = isStopped();
  const reason: RunEndReason = hasStopped
    ? 'StoppedByPerson'
    : run.roundsCompleted < run.roundsRequested
      ? 'Enough'
      : 'RoundsDone';
  if (!hasStopped) {
    await pause(1_500);
  }
  const endedAt = new Date().toISOString();
  const status = hasStopped ? 'Stopped' : 'Completed';
  change({ status, endReason: reason, endedAt });
  stage.tellTeam(idle);
  stage.post(checkpointOf(stage, run, reason));
}

function checkpointOf(stage: DemoStage, run: TeamRun, reason: RunEndReason): ChatMessage {
  return {
    id: stage.nextMessageId(),
    mapId: stage.mapId,
    author: actorOf('facilitator'),
    kind: 'Checkpoint',
    content:
      reason === 'StoppedByPerson'
        ? 'You stopped the team. What was done until then is on the map.'
        : 'The team looked for income on days with bad weather. Look at the deliveries first: they clash with the busiest hour of the day.',
    mentions: [],
    linkedNodeIds: [],
    runId: run.id,
    clientMessageId: null,
    createdAt: new Date().toISOString(),
    questions: null,
    documentId: null,
    cost: run.costSoFar,
    checkpoint: {
      status: run.status,
      reason,
      rounds: run.roundsCompleted,
      counts: run.counts,
      cost: run.costSoFar,
      currency: 'EUR',
    },
  };
}

function actorOf(id: string): Actor {
  return { kind: 'Agent', id, displayName: team.find((agent) => agent.id === id)?.name ?? id };
}
