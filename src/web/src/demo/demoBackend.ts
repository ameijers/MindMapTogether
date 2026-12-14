import type { Backend, MapEvents } from '../api/backend';
import { emptyOutcome } from '../map/outcome';
import { predict } from '../map/rules';
import { fromSnapshot, withChanges, type MapState } from '../map/state';
import type {
  ChatMessage,
  DocumentText,
  MapDocument,
  MapInfo,
  MapRole,
  Operation,
  OperationChanges,
  OperationPayload,
} from '../map/types';
import { ApiError } from '../api/httpApi';
import { idle, letSpeak, team, type DemoStage } from './demoAgents';
import { demoFile, demoLink, sampleDocuments } from './demoDocuments';
import { me, sampleMap, sampleMessages, sampleSnapshot, sam } from './sampleMap';

const answerAfter = 120;
const readAfter = 2_500;

interface Room {
  info: MapInfo;
  state: MapState;
  operations: Operation[];
  messages: ChatMessage[];
  documents: DocumentText[];
}

/** Does what the server does, in this browser tab and only as far as the demo page needs it. */
export function createDemoBackend(role: MapRole): Backend {
  const rooms = new Map<string, Room>();
  const listeners = new Map<string, Set<MapEvents>>();

  function open(
    info: MapInfo,
    messages: ChatMessage[],
    state: MapState,
    documents: DocumentText[] = [],
  ) {
    rooms.set(info.id, {
      info: { ...info, myRole: role },
      state,
      operations: [],
      messages,
      documents,
    });
  }
  open(sampleMap, sampleMessages, fromSnapshot(sampleSnapshot), [...sampleDocuments]);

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
      ...details,
    };
    room.operations.push(operation);
    room.state = withChanges(state, operation.seq, changes);
    room.info = { ...info, phase: room.state.phase, updatedAt: operation.timestamp };
    tell(info.id, (events) => {
      events.onOperation(operation);
    });
  }

  /** Only editors get an answer, as on the server. */
  function askAgents(mapId: string, agentIds: readonly string[], isNewMap = false) {
    if (role === 'Viewer') {
      return;
    }
    const stage: DemoStage = {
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
      suggest: (agent, label, runId) => {
        const room = roomOf(mapId);
        const { state } = room;
        const id = crypto.randomUUID();
        const payload = { kind: 'AddNode', nodeId: id, parentId: state.rootNodeId, label } as const;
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
    void letSpeak(stage, agentIds, isNewMap);
  }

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
        askAgents(id, ['facilitator'], true);
        return roomOf(id).info;
      },
      deleteMap: async (mapId) => {
        await wait();
        rooms.delete(mapId);
      },
      setWebResearch: async (mapId, webResearchEnabled) => {
        await wait();
        const room = roomOf(mapId);
        room.info = { ...room.info, settings: { ...room.info.settings, webResearchEnabled } };
        tell(mapId, (events) => {
          events.onSettings({ mapId, webResearchEnabled });
        });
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
            webResearchEnabled: roomOf(mapId).info.settings.webResearchEnabled,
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
    }),
  };
}

let messageCount = 0;

/** Comes after everything that is there, as with the real ids. */
function messageId(room: Room): string {
  messageCount += 1;
  return `z${String(room.messages.length + messageCount).padStart(6, '0')}`;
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
