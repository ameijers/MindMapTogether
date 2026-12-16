import type { Backend, MapEvents } from '../api/backend';
import { demoRelation } from './demoRelations';
import { emptyOutcome } from '../map/outcome';
import { predict } from '../map/rules';
import { fromSnapshot, withChanges, type MapState } from '../map/state';
import type {
  ChatMessage,
  CostItem,
  DocumentText,
  MapDocument,
  DeletedMap,
  MapInfo,
  MapRole,
  Operation,
  OperationChanges,
  OperationPayload,
  TeamRun,
} from '../map/types';
import { ApiError } from '../api/httpApi';
import { strings } from '../strings';
import { idle, letSpeak, team, type DemoStage } from './demoAgents';
import { bigSnapshot } from './bigMap';
import { demoFile, demoLink, sampleDocuments } from './demoDocuments';
import { workTogether } from './demoRun';
import {
  me,
  sampleCosts,
  sampleMap,
  sampleMessages,
  sampleRuns,
  sampleSnapshot,
  sam,
} from './sampleMap';

const answerAfter = 120;
const readAfter = 2_500;

interface Room {
  info: MapInfo;
  state: MapState;
  operations: Operation[];
  messages: ChatMessage[];
  documents: DocumentText[];
  runs: TeamRun[];
  costs: CostItem[];
}

/** Does what the server does, in this browser tab and only as far as the demo page needs it. */
/** `withBigMap` adds a map of 500 nodes, to see how the app copes with that. */
export function createDemoBackend(role: MapRole, withBigMap = false): Backend {
  const rooms = new Map<string, Room>();
  const deleted = new Map<string, { room: Room; deletedAt: string }>();
  const listeners = new Map<string, Set<MapEvents>>();

  function open(
    info: MapInfo,
    messages: ChatMessage[],
    state: MapState,
    documents: DocumentText[] = [],
    runs: TeamRun[] = [],
    costs: CostItem[] = [],
  ) {
    rooms.set(info.id, {
      info: { ...info, myRole: role },
      state,
      operations: [],
      messages,
      documents,
      runs,
      costs,
    });
  }
  open(
    sampleMap,
    sampleMessages,
    fromSnapshot(sampleSnapshot),
    [...sampleDocuments],
    [...sampleRuns],
    [...sampleCosts],
  );
  if (withBigMap) {
    open(
      { ...sampleMap, id: 'big', title: 'Five hundred nodes', phase: 'Converge', version: 1 },
      [],
      fromSnapshot(bigSnapshot('big')),
      [],
      [],
      [],
    );
  }

  function roomOf(mapId: string): Room {
    const room = rooms.get(mapId);
    if (!room) {
      throw new Error('This map does not exist.');
    }
    return room;
  }

  function tell(mapId: string, what: (events: MapEvents) => void) {
    setTimeout(() => {
      listeners.get(mapId)?.forEach(what);
    }, answerAfter);
  }

  function apply(room: Room, clientOpId: string, payload: OperationPayload) {
    const { info } = room;
    const changes = calculate(room, payload);
    if (!changes) {
      tell(info.id, (events) => {
        events.onRejected({
          mapId: info.id,
          clientOpId,
          reason: 'Invalid',
          message: 'The demo cannot do this.',
        });
      });
      return;
    }

    record(room, payload, changes, { clientOpId });
  }

  function record(
    room: Room,
    payload: OperationPayload,
    changes: OperationChanges,
    details: Partial<Operation>,
  ) {
    const { state, info } = room;
    const operation: Operation = {
      id: crypto.randomUUID(),
      mapId: info.id,
      seq: state.version + 1,
      type: payload.kind,
      actor: me,
      payload,
      status: 'Accepted',
      runId: null,
      clientOpId: null,
      timestamp: new Date().toISOString(),
      changes,
      before: beforeOf(state, changes),
      ...details,
    };
    room.operations.push(operation);
    room.state = withChanges(state, operation.seq, changes);
    room.info = { ...info, phase: room.state.phase, updatedAt: operation.timestamp };
    tell(info.id, (events) => {
      events.onOperation(operation);
    });
  }

  function stageOf(mapId: string): DemoStage {
    return {
      mapId,
      nextMessageId: () => messageId(roomOf(mapId)),
      tellDelta: (delta) => {
        tell(mapId, (events) => {
          events.onMessageDelta(delta);
        });
      },
      tellTeam: (status) => {
        tell(mapId, (events) => {
          events.onTeam(status);
        });
      },
      post: (message) => {
        roomOf(mapId).messages.push(message);
        tell(mapId, (events) => {
          events.onMessage(message);
        });
      },
      suggest: (agent, label, runId, parentId) => {
        const room = roomOf(mapId);
        const { state } = room;
        const id = crypto.randomUUID();
        const payload = {
          kind: 'AddNode',
          nodeId: id,
          parentId: parentId ?? state.rootNodeId,
          label,
        } as const;
        const changes = difference(state, predict(state, payload, agent));
        if (changes) {
          const nodes = changes.nodes.map((node) => ({
            ...node,
            status: 'Proposed' as const,
            runId,
          }));
          record(room, payload, { ...changes, nodes }, { actor: agent, status: 'Proposed', runId });
        }
        return id;
      },
    };
  }

  /** Only editors get an answer, as on the server. */
  function askAgents(mapId: string, agentIds: readonly string[], isNewMap = false) {
    if (role !== 'Viewer') {
      void letSpeak(stageOf(mapId), agentIds, isNewMap).then(() => {
        agentIds.forEach((agent) => {
          spend(mapId, agent, 0.004);
        });
      });
    }
  }

  function spend(mapId: string, agent: string, cost: number) {
    const room = roomOf(mapId);
    const service = agent === 'critic' || agent === 'builder' ? 'reasoning-model' : 'fast-model';
    room.costs.push({ agent, service, cost });
    tell(mapId, (events) => {
      events.onUsage(usageOf(room));
    });
  }

  const usageOf = (room: Room) => ({
    mapId: room.info.id,
    mapCost: totalOf(room.costs),
    currency: 'EUR',
  });

  const stopped = new Set<string>();

  const currentRun = (room: Room) => room.runs.find(({ status }) => status === 'Running');

  function changeDocument(mapId: string, documentId: string, change: Partial<MapDocument>) {
    const room = roomOf(mapId);
    room.documents = room.documents.map((item) =>
      item.document.id === documentId
        ? { ...item, document: { ...item.document, ...change } }
        : item,
    );
    tell(mapId, (events) => {
      events.onDocument({ mapId, documentId, status: change.status ?? null, error: null });
    });
  }

  /** Takes a moment, like the real service. */
  function read(mapId: string, { document, passages }: DocumentText) {
    const isNew = document.readAt === null;
    changeDocument(mapId, document.id, { status: 'Processing', error: null });
    setTimeout(() => {
      const hasText = passages.length > 0;
      changeDocument(mapId, document.id, {
        status: hasText ? 'Ready' : 'Failed',
        error: hasText ? null : 'No text was found in this document.',
        hasText,
        readAt: hasText ? new Date().toISOString() : null,
      });
      if (hasText && isNew) {
        const message: ChatMessage = {
          id: messageId(roomOf(mapId)),
          mapId,
          author: { kind: 'System', id: 'system', displayName: 'MindMapTogether' },
          kind: 'System',
          content: `“${document.title}” was added. The agents can now use it.`,
          mentions: [],
          linkedNodeIds: [],
          runId: null,
          clientMessageId: null,
          createdAt: new Date().toISOString(),
          questions: null,
          documentId: document.id,
          cost: null,
          checkpoint: null,
        };
        roomOf(mapId).messages.push(message);
        tell(mapId, (events) => {
          events.onMessage(message);
        });
      }
    }, readAfter);
  }

  function addDocument(mapId: string, item: DocumentText) {
    roomOf(mapId).documents.push(item);
    read(mapId, item);
  }

  function documentOf(mapId: string, documentId: string): DocumentText {
    const item = roomOf(mapId).documents.find(({ document }) => document.id === documentId);
    if (!item) {
      throw new ApiError(404, 'This document does not exist.');
    }
    return item;
  }

  const wait = () => new Promise((resolve) => setTimeout(resolve, answerAfter));

  return {
    me,
    signIn: () => undefined,
    signOut: () => undefined,
    api: {
      listAgents: () => Promise.resolve(team),
      listMaps: async () => {
        await wait();
        return [...rooms.values()].map((room) => room.info);
      },
      getMap: async (mapId) => {
        await wait();
        return roomOf(mapId).info;
      },
      createMap: async (map) => {
        await wait();
        const id = crypto.randomUUID();
        const now = new Date().toISOString();
        const root = sampleSnapshot.nodes.find((node) => node.parentId === null);
        const rootNodeId = crypto.randomUUID();
        open(
          { ...sampleMap, ...map, id, phase: 'Seed', createdAt: now, updatedAt: now },
          [],
          fromSnapshot({
            mapId: id,
            version: 0,
            rootNodeId,
            phase: 'Seed',
            nodes: root ? [{ ...root, id: rootNodeId, mapId: id, label: map.title }] : [],
            edges: [],
            proposedChanges: [],
            outcome: emptyOutcome(id, now),
          }),
        );
        // The agents wait until people let them start.
        return roomOf(id).info;
      },
      deleteMap: async (mapId) => {
        await wait();
        deleted.set(mapId, { room: roomOf(mapId), deletedAt: new Date().toISOString() });
        rooms.delete(mapId);
      },
      listDeletedMaps: async () => {
        await wait();
        return [...deleted.values()]
          .map(({ room, deletedAt }): DeletedMap => ({ map: room.info, deletedAt }))
          .reverse();
      },
      restoreMap: async (mapId) => {
        await wait();
        const found = deleted.get(mapId);
        if (!found) {
          throw new ApiError(404, 'This map can no longer be restored.');
        }
        deleted.delete(mapId);
        rooms.set(mapId, found.room);
        return found.room.info;
      },
      suggestRelation: async (mapId, fromId, toId) => {
        await wait();
        const room = roomOf(mapId);
        if (room.info.settings.suggestRelations === false) {
          return null;
        }
        const from = room.state.nodes[fromId];
        const to = room.state.nodes[toId];
        return from && to ? demoRelation(from, to) : null;
      },
      updateSettings: async (mapId, change) => {
        await wait();
        const room = roomOf(mapId);
        const settings = { ...room.info.settings, ...change };
        room.info = { ...room.info, settings };
        tell(mapId, (events) => {
          events.onSettings({ mapId, ...settings });
        });
      },
      getMapUsage: async (mapId) => {
        await wait();
        const { costs, info } = roomOf(mapId);
        return {
          total: totalOf(costs),
          budget: info.settings.mapBudget,
          currency: 'EUR',
          items: costs,
        };
      },
      getMyUsage: async () => {
        await wait();
        const items = [...rooms.values()].flatMap((room) => room.costs);
        return { total: totalOf(items), budget: 10, currency: 'EUR', items };
      },
      listRuns: async (mapId) => {
        await wait();
        return roomOf(mapId).runs;
      },
      estimateRun: async (_, rounds) => {
        await wait();
        return { low: 0.008 * rounds, high: 0.031 * rounds, currency: 'EUR' };
      },
      getSnapshot: async (mapId) => {
        await wait();
        const { state } = roomOf(mapId);
        return {
          ...state,
          nodes: Object.values(state.nodes),
          edges: Object.values(state.links),
          proposedChanges: Object.values(state.proposedChanges),
        };
      },
      getOperations: async (mapId, since) => {
        await wait();
        return {
          operations: roomOf(mapId).operations.filter((operation) => operation.seq > since),
          hasMore: false,
        };
      },
      getMessages: async (mapId, before) => {
        await wait();
        return before ? [] : roomOf(mapId).messages;
      },
      listDocuments: async (mapId) => {
        await wait();
        return {
          isAvailable: true,
          isInternetAvailable: true,
          maxFileMegabytes: 25,
          maxDocuments: 20,
          maxPages: 300,
          documents: roomOf(mapId).documents.map((item) => item.document),
        };
      },
      addFile: async (mapId, file) => {
        await wait();
        addDocument(mapId, await demoFile(file));
      },
      addLink: async (mapId, url) => {
        await wait();
        addDocument(mapId, demoLink(url));
      },
      getDocumentText: async (mapId, documentId) => {
        await wait();
        return documentOf(mapId, documentId);
      },
      getDocumentFile: async (mapId, documentId) => {
        await wait();
        return new Blob([
          documentOf(mapId, documentId)
            .passages.map((passage) => passage.text)
            .join('\n\n'),
        ]);
      },
      readDocumentAgain: async (mapId, documentId) => {
        await wait();
        read(mapId, documentOf(mapId, documentId));
      },
      startAgents: async (mapId) => {
        await wait();
        askAgents(mapId, ['facilitator'], true);
      },
      draftFromDocument: async (mapId) => {
        await wait();
        askAgents(mapId, ['facilitator']);
      },
      deleteDocument: async (mapId, documentId) => {
        await wait();
        const room = roomOf(mapId);
        room.documents = room.documents.filter(({ document }) => document.id !== documentId);
        tell(mapId, (events) => {
          events.onDocument({ mapId, documentId, status: null, error: null });
        });
      },
      // The server makes these files. Images are made in the browser, so they work here too.
      exportMap: async () => {
        await wait();
        throw new ApiError(400, strings.exports.needsServer);
      },
      importMap: async () => {
        await wait();
        throw new ApiError(400, strings.exports.needsServer);
      },
    },
    connect: (mapId, events) => ({
      start: () => {
        const others = listeners.get(mapId) ?? new Set();
        listeners.set(mapId, others.add(events));
        tell(mapId, () => {
          events.onStatus('connected');
          events.onJoined({
            mapId,
            version: roomOf(mapId).state.version,
            myRole: role,
            presenceId: 'me',
            writing: null,
            team: idle,
            settings: { mapId, ...roomOf(mapId).info.settings },
            usage: usageOf(roomOf(mapId)),
            run: currentRun(roomOf(mapId)) ?? null,
            present: [
              {
                mapId,
                presenceId: 'sam',
                userId: sam.id,
                displayName: sam.displayName,
                isOnline: true,
                isTyping: mapId === sampleMap.id,
              },
            ],
          });
        });
      },
      stop: () => {
        listeners.get(mapId)?.delete(events);
      },
      submit: (clientOpId, _, payload) => {
        apply(roomOf(mapId), clientOpId, payload);
        return Promise.resolve();
      },
      sendMessage: async (message) => {
        await wait();
        const room = roomOf(mapId);
        const stored: ChatMessage = {
          ...message,
          id: messageId(room),
          mapId,
          author: me,
          kind: 'Message',
          runId: null,
          createdAt: new Date().toISOString(),
          questions: null,
          documentId: null,
          cost: null,
          checkpoint: null,
        };
        room.messages.push(stored);
        const people = new Set(room.info.members.map((member) => member.userId));
        const agents = message.mentions.filter((id) => !people.has(id)).slice(0, 2);
        if (agents.length > 0 || message.mentions.length === 0) {
          askAgents(mapId, agents.length > 0 ? agents : ['facilitator']);
        }
        return stored;
      },
      sendTyping: () => undefined,
      startRun: async (newRun) => {
        await wait();
        const room = roomOf(mapId);
        const { rounds, ...rest } = newRun;
        const run: TeamRun = {
          ...rest,
          mapId,
          id: crypto.randomUUID(),
          status: 'Running',
          endReason: null,
          roundsCompleted: 0,
          roundsRequested: rounds,
          costSoFar: 0,
          startedBy: me.id,
          startedAt: new Date().toISOString(),
          endedAt: null,
          counts: { nodes: 0, changes: 0, risks: 0, accepted: 0 },
          rounds: [],
        };
        room.runs.unshift(run);
        void workTogether(
          stageOf(mapId),
          run,
          (changed, cost) => {
            room.runs = room.runs.map((item) => (item.id === changed.id ? changed : item));
            tell(mapId, (listener) => {
              listener.onRun(changed);
            });
            if (cost > 0) {
              spend(mapId, changed.rounds.at(-1)?.turns.at(-1)?.agent ?? 'facilitator', cost);
            }
          },
          () => stopped.has(run.id),
        );
        return run;
      },
      stopRun: async () => {
        await wait();
        const run = currentRun(roomOf(mapId));
        if (run) {
          stopped.add(run.id);
        }
      },
    }),
  };
}

const totalOf = (costs: readonly CostItem[]) => costs.reduce((sum, { cost }) => sum + cost, 0);

let messageCount = 0;

/** Comes after everything that is there, as with the real ids. */
function messageId(room: Room): string {
  messageCount += 1;
  return `z${String(room.messages.length + messageCount).padStart(6, '0')}`;
}

/** What the items that an operation changes were before it, as the log of the server has it. */
function beforeOf(state: MapState, changes: OperationChanges): OperationChanges {
  const old = <T extends { readonly id: string }>(
    items: Readonly<Record<string, T>>,
    changed: readonly T[],
  ) => changed.flatMap((item) => items[item.id] ?? []);
  return {
    nodes: old(state.nodes, changes.nodes),
    edges: old(state.links, changes.edges),
    proposedChanges: old(state.proposedChanges, changes.proposedChanges),
    phase: changes.phase === null ? null : state.phase,
    outcome: changes.outcome === null ? null : state.outcome,
  };
}

/** What an operation changes, or null when it changes nothing. */
function calculate(room: Room, payload: OperationPayload): OperationChanges | null {
  const { state } = room;
  if (payload.kind === 'Undo') {
    return revert(room, payload.operationId);
  }
  if (payload.kind === 'AcceptRun' || payload.kind === 'RejectRun') {
    const kind = payload.kind === 'AcceptRun' ? 'AcceptSuggestion' : 'RejectSuggestion';
    const isOpen = (item: { runId: string | null; status: string }) =>
      item.runId === payload.runId && item.status === 'Proposed';
    const ids = [
      ...Object.values(state.nodes),
      ...Object.values(state.links),
      ...Object.values(state.proposedChanges),
    ].flatMap((item) => (isOpen(item) ? [item.id] : []));
    return difference(
      state,
      ids.reduce((next, suggestionId) => predict(next, { kind, suggestionId }, me), state),
    );
  }
  return difference(state, predict(state, payload, me));
}

function difference(before: MapState, after: MapState): OperationChanges | null {
  const changed = <T>(old: Readonly<Record<string, T>>, current: Readonly<Record<string, T>>) =>
    Object.entries(current).flatMap(([id, item]) => (old[id] === item ? [] : [item]));
  return before === after
    ? null
    : {
        nodes: changed(before.nodes, after.nodes),
        edges: changed(before.links, after.links),
        proposedChanges: changed(before.proposedChanges, after.proposedChanges),
        phase: before.phase === after.phase ? null : after.phase,
        outcome: before.outcome === after.outcome ? null : after.outcome,
      };
}

/** Puts back what an operation changed, also when that operation was an undo itself. */
function revert(room: Room, operationId: string): OperationChanges | null {
  const index = room.operations.findIndex((operation) => operation.id === operationId);
  const undone = room.operations[index];
  if (!undone) {
    return null;
  }
  const before = room.operations
    .slice(0, index)
    .reduce(
      (state, operation) => withChanges(state, operation.seq, operation.changes),
      fromSnapshot(room.info.id === sampleMap.id ? sampleSnapshot : emptyLike(room.state)),
    );
  return {
    nodes: undone.changes.nodes.map(
      (node) => before.nodes[node.id] ?? { ...node, isDeleted: true },
    ),
    edges: undone.changes.edges.map(
      (edge) => before.links[edge.id] ?? { ...edge, isDeleted: true },
    ),
    proposedChanges: undone.changes.proposedChanges.flatMap(
      (change) => before.proposedChanges[change.id] ?? [],
    ),
    phase: undone.changes.phase === null ? null : before.phase,
    outcome: undone.changes.outcome === null ? null : before.outcome,
  };
}

/** A new map starts with nothing but its central topic. */
function emptyLike(state: MapState) {
  const root = state.nodes[state.rootNodeId];
  return {
    ...state,
    phase: 'Seed' as const,
    nodes: root ? [root] : [],
    edges: [],
    proposedChanges: [],
    outcome: emptyOutcome(state.mapId, state.outcome.updatedAt),
  };
}
