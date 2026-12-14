import type {
  Actor,
  ChatMessage,
  MapInfo,
  MapLink,
  MapNode,
  MessageKind,
  ProposedChange,
  Snapshot,
} from '../map/types';
import { team } from './demoAgents';

const mapId = 'demo';
export const me: Actor = { kind: 'Human', id: 'you', displayName: 'Robin Peters' };
export const sam: Actor = { kind: 'Human', id: 'sam', displayName: 'Sam de Wit' };

const agent = (id: string): Actor => ({
  kind: 'Agent',
  id,
  displayName: id.charAt(0).toUpperCase() + id.slice(1),
});

const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60_000).toISOString();

export const sampleMap: MapInfo = {
  id: mapId,
  title: 'Coffee bar for cyclists',
  goal: 'A plan for the first three months, good enough to show to the bank.',
  outcomeType: 'Plan',
  phase: 'Challenge',
  version: 40,
  myRole: 'Owner',
  members: [
    { userId: me.id, displayName: me.displayName, role: 'Owner' },
    { userId: sam.id, displayName: sam.displayName, role: 'Editor' },
  ],
  settings: { enabledAgents: team.map((agent) => agent.id), webResearchEnabled: false },
  createdAt: minutesAgo(3_000),
  updatedAt: minutesAgo(4),
};

let order = 0;

function node(
  id: string,
  parentId: string | null,
  label: string,
  change: Partial<MapNode> = {},
): MapNode {
  order += 1_000;
  return {
    id,
    mapId,
    parentId,
    label,
    body: null,
    type: 'Idea',
    status: 'Accepted',
    createdBy: me,
    sources: [],
    priority: null,
    manualPosition: null,
    order,
    tags: [],
    runId: null,
    isDeleted: false,
    ...change,
  };
}

function ghost(
  id: string,
  parentId: string,
  label: string,
  by: string,
  runId: string,
  change: Partial<MapNode> = {},
): MapNode {
  return node(id, parentId, label, { status: 'Proposed', createdBy: agent(by), runId, ...change });
}

function link(
  id: string,
  fromId: string,
  toId: string,
  relation: MapLink['relation'],
  change: Partial<MapLink> = {},
): MapLink {
  return {
    id,
    mapId,
    fromId,
    toId,
    relation,
    status: 'Accepted',
    createdBy: me,
    runId: null,
    isDeleted: false,
    ...change,
  };
}

const nodes: readonly MapNode[] = [
  node('root', null, 'Coffee bar for cyclists'),
  node('guests', 'root', 'Who comes here?', { type: 'Question' }),
  node('commuters', 'guests', 'Commuters on the fast cycle route', { priority: 'High' }),
  node('sport', 'guests', 'Sunday groups on racing bikes'),
  node('families', 'guests', 'Families with cargo bikes', { createdBy: sam }),
  node('offer', 'root', 'What do we offer?'),
  node('coffee', 'offer', 'Good coffee, ready in two minutes'),
  node('repair', 'offer', 'Small repairs while you wait', {
    body: 'Flat tyres, brakes and lights. Nothing that takes longer than one cup of coffee.',
  }),
  node('subscription', 'offer', 'Monthly coffee subscription', { createdBy: sam }),
  node('place', 'root', 'Location'),
  node('route', 'place', '2,400 cyclists pass the bridge every working day', {
    type: 'Evidence',
    createdBy: agent('researcher'),
    sources: [
      {
        kind: 'Document',
        documentId: 'count',
        title: 'Cycle traffic count 2025.pdf',
        location: 'Page 12',
        snippet: 'On working days an average of 2,400 cyclists cross the bridge.',
        url: null,
        passageId: 'p3',
      },
      {
        kind: 'Web',
        documentId: 'deleted',
        title: 'Cycling in the region',
        location: 'Routes',
        snippet: 'The fast cycle route over the bridge opened in 2024.',
        url: 'https://example.com/cycling',
        passageId: 'p1',
      },
    ],
  }),
  node('bridge', 'place', 'Rent the kiosk next to the bridge', {
    type: 'Decision',
    priority: 'High',
  }),
  node('money', 'root', 'Money'),
  node('start', 'money', 'Starting costs around 45,000 euros'),
  node('rent', 'money', 'Rent goes up after the first year', { type: 'Risk' }),
  node('next', 'root', 'First steps'),
  node('council', 'next', 'Ask the council about the permit', {
    type: 'Action',
    priority: 'Medium',
  }),
  node('test', 'next', 'Try it for a week with a coffee cart', { type: 'Action', createdBy: sam }),

  ghost('winter', 'guests', 'How many still cycle in winter?', 'critic', 'run-2', {
    type: 'Question',
  }),
  ghost('rain', 'money', 'Two rainy months cost a third of the turnover', 'critic', 'run-2', {
    type: 'Risk',
  }),
  ghost('wash', 'offer', 'Wash your bike for 2 euros', 'explorer', 'run-1'),
  ghost('charge', 'offer', 'Free charging for e-bikes', 'explorer', 'run-1'),
  ghost('charge-cost', 'charge', 'Six charging points fit on the terrace', 'explorer', 'run-1'),
];

const changes: readonly ProposedChange[] = [
  {
    id: 'change-1',
    seq: 38,
    payload: { kind: 'UpdateNode', nodeId: 'money', label: 'Costs and income' },
    status: 'Proposed',
    createdBy: agent('structurer'),
    runId: 'run-3',
    createdAt: minutesAgo(6),
  },
  {
    id: 'change-2',
    seq: 39,
    payload: { kind: 'MoveNode', nodeId: 'subscription', newParentId: 'money' },
    status: 'Proposed',
    createdBy: agent('structurer'),
    runId: 'run-3',
    createdAt: minutesAgo(6),
  },
  {
    id: 'change-3',
    seq: 40,
    payload: { kind: 'SetPhase', phase: 'Converge' },
    status: 'Proposed',
    createdBy: agent('facilitator'),
    runId: 'run-3',
    createdAt: minutesAgo(5),
  },
];

export const sampleSnapshot: Snapshot = {
  mapId,
  version: 40,
  rootNodeId: 'root',
  phase: 'Challenge',
  nodes,
  edges: [
    link('link-1', 'route', 'commuters', 'Supports', { createdBy: agent('researcher') }),
    link('link-2', 'repair', 'coffee', 'Contradicts'),
    link('link-3', 'council', 'bridge', 'DependsOn'),
    link('link-4', 'test', 'start', 'RelatedTo', {
      status: 'Proposed',
      createdBy: agent('structurer'),
      runId: 'run-3',
    }),
  ],
  proposedChanges: changes,
  outcome: {
    mapId,
    summary:
      'A coffee bar for cyclists at the bridge, on the busiest cycle route of the town. Commuters in the morning are the main guests. What the bar earns in winter is still unknown.',
    summaryEditedBy: null,
    keyIdeas: [
      {
        id: 'idea-1',
        text: 'Give cyclists a reason to stop that takes as long as a coffee.',
        detail: 'Charging, washing, pumping up tyres.',
        nodeId: 'offer',
        editedBy: null,
      },
    ],
    decisions: [
      {
        id: 'decision-1',
        text: 'The kiosk at the bridge is the place to start.',
        detail: 'It is on the route, and it is for rent now.',
        nodeId: 'bridge',
        editedBy: sam,
      },
    ],
    openQuestions: [
      {
        id: 'question-1',
        text: 'How many cyclists come by in January?',
        detail: null,
        nodeId: 'winter',
        editedBy: null,
      },
    ],
    nextSteps: [
      {
        id: 'step-1',
        text: 'Ask the council for the winter count.',
        owner: 'Sam',
        dueDate: '2027-01-15',
        nodeId: null,
        editedBy: null,
      },
    ],
    updatedAt: minutesAgo(4),
  },
};

let number = 0;

function message(
  author: Actor,
  minutes: number,
  kind: MessageKind,
  content: string,
  linkedNodeIds: readonly string[] = [],
  runId: string | null = null,
): ChatMessage {
  number += 1;
  return {
    id: `m${String(number).padStart(6, '0')}`,
    mapId,
    author,
    kind,
    content,
    mentions: [],
    linkedNodeIds,
    runId,
    clientMessageId: null,
    createdAt: minutesAgo(minutes),
    questions: null,
    documentId: null,
  };
}

const system: Actor = { kind: 'System', id: 'system', displayName: 'MindMapTogether' };

export const sampleMessages: ChatMessage[] = [
  message(
    agent('facilitator'),
    52,
    'Message',
    'Good start. Two questions before we go wide:\n\n1. Is this about **one** place, or should it be able to grow?\n2. What would make the bank say yes?',
  ),
  message(me, 50, 'Message', 'One place. The bank wants to see that we know our numbers.'),
  message(sam, 49, 'Message', '@Explorer what else would make a cyclist stop?', ['offer']),
  message(
    agent('explorer'),
    48,
    'Message',
    'Things you can only do when you *stop anyway*: charging, washing, pumping up tyres. I put two ideas on the map.',
    ['wash', 'charge'],
    'run-1',
  ),
  message(system, 31, 'System', 'Sam de Wit moved the map to the phase Challenge'),
  message(
    agent('researcher'),
    30,
    'Message',
    'The traffic count supports the location. Most of them pass before nine:\n\n| Time | Cyclists |\n|---|---|\n| 7–9 | 1,050 |\n| 9–16 | 520 |\n| 16–19 | 830 |',
    ['route', 'commuters'],
  ),
  message(
    agent('critic'),
    12,
    'HandRaise',
    'Nearly all numbers are from **May and June**. Without a winter count the income is a guess. Can we get the figures for January?',
    ['rain', 'winter'],
    'run-2',
  ),
  message(
    agent('facilitator'),
    8,
    'Summary',
    '- The kiosk at the bridge is **decided**\n- Commuters are the main guests\n- Open: winter, and what happens to the rent after year one',
    ['bridge', 'commuters', 'rent'],
  ),
  message(
    agent('facilitator'),
    5,
    'Checkpoint',
    'The team worked for two rounds. The Structurer has three suggestions to tidy up the money branch. Have a look before we go on to *Converge*.',
    ['money'],
    'run-3',
  ),
  message(me, 4, 'Message', '@Sam de Wit shall we look at the winter numbers first?', ['winter']),
];
