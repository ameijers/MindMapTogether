import type { AgentInfo } from '../agents/agents';
import type { Actor, ChatMessage, HumanQuestion, MessageDelta, TeamStatus } from '../map/types';

/** The team of README section 5.1, also those that the app does not have yet. */
export const team: readonly AgentInfo[] = [
  {
    id: 'facilitator',
    name: 'Facilitator',
    role: 'Guides the conversation',
    color: 'blue',
    model: 'reasoning-model',
    thinking: 'Medium',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'explorer',
    name: 'Explorer',
    role: 'Brings ideas',
    color: 'teal',
    model: 'reasoning-model',
    thinking: 'Medium',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'researcher',
    name: 'Researcher',
    role: 'Looks for evidence',
    color: 'purple',
    model: 'fast-model',
    thinking: 'Low',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'critic',
    name: 'Critic',
    role: 'Finds gaps and risks',
    color: 'cranberry',
    model: 'reasoning-model',
    thinking: 'Low',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'structurer',
    name: 'Structurer',
    role: 'Keeps the map tidy',
    color: 'brass',
    model: 'fast-model',
    thinking: 'Low',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'builder',
    name: 'Builder',
    role: 'Writes the outcome',
    color: 'forest',
    model: 'reasoning-model',
    thinking: 'Medium',
    models: ['fast-model', 'reasoning-model'],
  },
];

interface Answer {
  readonly text: string;
  /** New branches to suggest. */
  readonly ideas: readonly string[];
  readonly questions: readonly HumanQuestion[] | null;
}

const welcome: Answer = {
  text: 'Welcome! I have put a few first branches on the map. They are suggestions: accept what fits and reject the rest.',
  ideas: ['Who it is for', 'What makes it special', 'What it costs', 'First steps'],
  questions: [
    {
      text: 'Who is this for in the first place?',
      options: ['Ourselves', 'Customers', 'Investors'],
    },
    { text: 'When should it be ready?', options: [] },
  ],
};

const answer: Answer = {
  text: 'This is the **demo**, so I only know one answer. In the real app I look at the map first, and then I would add something like this.',
  ideas: ['An idea from the demo'],
  questions: null,
};

export interface DemoStage {
  readonly mapId: string;
  readonly tellDelta: (delta: MessageDelta) => void;
  readonly tellTeam: (status: TeamStatus) => void;
  readonly post: (message: ChatMessage) => void;
  /** Returns the id of the new node. */
  readonly suggest: (agent: Actor, label: string, runId: string, parentId?: string) => string;
  readonly nextMessageId: () => string;
}

export const idle: TeamStatus = {
  activity: 'Idle',
  speaker: null,
  next: [],
  hasNothingToAdd: false,
};

const wait = (milliseconds: number) => new Promise((resolve) => setTimeout(resolve, milliseconds));

/** Thinks for a moment, makes suggestions and writes its message in pieces, like the real ones. */
export async function letSpeak(
  stage: DemoStage,
  agentIds: readonly string[],
  isNewMap: boolean,
): Promise<void> {
  const runId = crypto.randomUUID();
  const { text, ideas, questions } = isNewMap ? welcome : answer;
  const speakers = team
    .filter((agent) => agentIds.includes(agent.id))
    .map(({ id, name }): Actor => ({ kind: 'Agent', id, displayName: name }));
  stage.tellTeam({ ...idle, activity: 'Waiting' });
  await wait(900);
  if (speakers.length === 1) {
    stage.tellTeam({ ...idle, activity: 'Choosing' });
    await wait(900);
  }
  for (const [index, author] of speakers.entries()) {
    stage.tellTeam({
      ...idle,
      activity: 'Working',
      speaker: author,
      next: speakers.slice(index + 1),
    });
    const messageId = stage.nextMessageId();
    const tell = (offset: number, delta: string) => {
      stage.tellDelta({
        mapId: stage.mapId,
        messageId,
        author,
        offset,
        delta,
        isCancelled: false,
      });
    };

    await wait(700);
    tell(0, '');
    await wait(1_500);
    const linkedNodeIds = ideas.map((label) => stage.suggest(author, label, runId));
    for (let offset = 0; offset < text.length; offset += 25) {
      tell(offset, text.slice(offset, offset + 25));
      await wait(300);
    }
    stage.post({
      id: messageId,
      mapId: stage.mapId,
      author,
      kind: 'Message',
      content: text,
      mentions: [],
      linkedNodeIds,
      runId,
      clientMessageId: null,
      createdAt: new Date().toISOString(),
      questions,
      documentId: null,
      cost: 0.004,
      checkpoint: null,
    });
  }
  stage.tellTeam(idle);
}
