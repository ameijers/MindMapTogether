import type { AgentInfo } from '../agents/agents';
import { emptyOutcome } from '../map/outcome';
import { fromSnapshot, type MapState } from '../map/state';
import type {
  Actor,
  DocumentList,
  MapDocument,
  MapLink,
  MapNode,
  Operation,
  OperationPayload,
  ProposedChange,
  Snapshot,
} from '../map/types';

export const alice: Actor = { kind: 'Human', id: 'alice', displayName: 'Alice' };
export const bob: Actor = { kind: 'Human', id: 'bob', displayName: 'Bob' };
export const critic: Actor = { kind: 'Agent', id: 'critic', displayName: 'Critic' };

/** The agents that the tests know. */
export const team: readonly AgentInfo[] = [
  {
    id: 'facilitator',
    name: 'Facilitator',
    role: 'Leads',
    color: 'blue',
    model: 'reasoning-model',
    thinking: 'Medium',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'explorer',
    name: 'Explorer',
    role: 'Finds ideas',
    color: 'teal',
    model: 'reasoning-model',
    thinking: 'Medium',
    models: ['fast-model', 'reasoning-model'],
  },
  {
    id: 'critic',
    name: 'Critic',
    role: 'Finds gaps',
    color: 'cranberry',
    model: 'reasoning-model',
    thinking: 'Low',
    models: ['fast-model', 'reasoning-model'],
  },
];

const timestamp = '2026-01-01T10:00:00Z';

export function node(id: string, parentId: string | null, change: Partial<MapNode> = {}): MapNode {
  return {
    id,
    mapId: 'map',
    parentId,
    label: id,
    body: null,
    type: 'Idea',
    status: 'Accepted',
    createdBy: alice,
    sources: [],
    priority: null,
    manualPosition: null,
    order: 0,
    tags: [],
    runId: null,
    isDeleted: false,
    ...change,
  };
}

export function ghost(id: string, parentId: string, change: Partial<MapNode> = {}): MapNode {
  return node(id, parentId, { status: 'Proposed', createdBy: critic, runId: 'run', ...change });
}

export function link(
  id: string,
  fromId: string,
  toId: string,
  change: Partial<MapLink> = {},
): MapLink {
  return {
    id,
    mapId: 'map',
    fromId,
    toId,
    relation: 'RelatedTo',
    status: 'Accepted',
    createdBy: alice,
    runId: null,
    isDeleted: false,
    ...change,
  };
}

export function proposal(id: string, payload: OperationPayload, seq = 1): ProposedChange {
  return {
    id,
    seq,
    payload,
    status: 'Proposed',
    createdBy: critic,
    runId: 'run',
    createdAt: timestamp,
  };
}

export function snapshot(change: Partial<Snapshot> = {}): Snapshot {
  return {
    mapId: 'map',
    version: 0,
    rootNodeId: 'root',
    phase: 'Seed',
    nodes: [node('root', null)],
    edges: [],
    proposedChanges: [],
    outcome: emptyOutcome('map', timestamp),
    ...change,
  };
}

/** A map with these nodes below or next to the central topic "root". */
export function mapWith(nodes: readonly MapNode[], change: Partial<Snapshot> = {}): MapState {
  return fromSnapshot(snapshot({ nodes: [node('root', null), ...nodes], ...change }));
}

export function mapDocument(id: string, change: Partial<MapDocument> = {}): MapDocument {
  return {
    id,
    kind: 'File',
    format: 'Pdf',
    title: `${id}.pdf`,
    url: null,
    sizeBytes: 1_000,
    status: 'Ready',
    error: null,
    hasText: true,
    pageCount: 3,
    isTruncated: false,
    addedBy: alice,
    addedAt: timestamp,
    readAt: timestamp,
    ...change,
  };
}

export function documentList(documents: readonly MapDocument[] = []): DocumentList {
  return {
    isAvailable: true,
    isInternetAvailable: true,
    maxFileMegabytes: 25,
    maxDocuments: 20,
    maxPages: 300,
    documents,
  };
}

/** What the server sends after adding a node. */
export function nodeAdded(seq: number, added: MapNode, change: Partial<Operation> = {}): Operation {
  return {
    id: `op-${String(seq)}`,
    mapId: 'map',
    seq,
    type: 'AddNode',
    actor: bob,
    payload: {
      kind: 'AddNode',
      nodeId: added.id,
      parentId: added.parentId ?? '',
      label: added.label,
    },
    status: 'Accepted',
    runId: null,
    clientOpId: null,
    timestamp,
    changes: { nodes: [added], edges: [], proposedChanges: [], phase: null, outcome: null },
    ...change,
  };
}
