import { AriaLiveAnnouncer, FluentProvider } from '@fluentui/react-components';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import type { ReactNode } from 'react';
import { vi } from 'vitest';
import { AgentsContext } from '../agents/agents';
import { BackendContext, type Backend, type MapApi, type MapEvents } from '../api/backend';
import type {
  ChatMessage,
  MapInfo,
  MapRole,
  MapSettingsChange,
  NewRun,
  OperationPayload,
  Snapshot,
  TeamRun,
  TeamStatus,
} from '../map/types';
import { RoomContext } from '../room/RoomContext';
import { createRoomSession } from '../room/session';
import { lightTheme } from '../theme/themes';
import { alice, bob, documentList, snapshot, team } from './mapFixture';

export const mapInfo: MapInfo = {
  id: 'map',
  title: 'Coffee bar',
  goal: 'A plan',
  outcomeType: 'Plan',
  phase: 'Seed',
  version: 0,
  myRole: 'Owner',
  members: [
    { userId: alice.id, displayName: alice.displayName, role: 'Owner' },
    { userId: bob.id, displayName: bob.displayName, role: 'Editor' },
  ],
  settings: {
    enabledAgents: team.map((agent) => agent.id),
    webResearchEnabled: false,
    runBudget: 1,
    mapBudget: 10,
  },
  createdAt: '2026-01-01T10:00:00Z',
  updatedAt: '2026-01-01T10:00:00Z',
};

export const settings: MapSettingsChange = {
  mapId: 'map',
  webResearchEnabled: false,
  runBudget: 1,
  mapBudget: 10,
};

export function teamRun(change: Partial<TeamRun> = {}): TeamRun {
  return {
    mapId: 'map',
    id: 'run',
    status: 'Running',
    endReason: null,
    roundsCompleted: 0,
    roundsRequested: 3,
    budget: 1,
    costSoFar: 0,
    policy: 'ReviewAtCheckpoint',
    focusNodeId: null,
    goal: null,
    startedBy: alice.id,
    startedAt: '2026-01-01T10:00:00Z',
    endedAt: null,
    counts: { nodes: 0, changes: 0, risks: 0, accepted: 0 },
    rounds: [],
    ...change,
  };
}

export const idleTeam: TeamStatus = {
  activity: 'Idle',
  speaker: null,
  next: [],
  hasNothingToAdd: false,
};

export function message(id: string, change: Partial<ChatMessage> = {}): ChatMessage {
  return {
    id,
    mapId: 'map',
    author: bob,
    kind: 'Message',
    content: id,
    mentions: [],
    linkedNodeIds: [],
    runId: null,
    clientMessageId: null,
    createdAt: '2026-01-01T10:00:00Z',
    questions: null,
    documentId: null,
    cost: null,
    checkpoint: null,
    ...change,
  };
}

/** A server that remembers what it was asked and answers with what the test gives it. */
export function fakeBackend(api: Partial<MapApi> = {}) {
  const submit = vi.fn<(payload: OperationPayload) => void>();
  const sendMessage = vi.fn((sent: Parameters<ReturnType<Backend['connect']>['sendMessage']>[0]) =>
    Promise.resolve(message('sent', { ...sent, author: alice })),
  );
  const sendTyping = vi.fn();
  const startRun = vi.fn((run: NewRun) =>
    Promise.resolve(teamRun({ roundsRequested: run.rounds })),
  );
  const stopRun = vi.fn(() => Promise.resolve());
  let events: MapEvents | undefined;

  const backend: Backend = {
    me: alice,
    signIn: vi.fn(),
    signOut: vi.fn(),
    api: {
      listAgents: () => Promise.resolve(team),
      listMaps: () => Promise.resolve([mapInfo]),
      getMap: () => Promise.resolve(mapInfo),
      createMap: () => Promise.resolve(mapInfo),
      deleteMap: () => Promise.resolve(),
      listDeletedMaps: () => Promise.resolve([]),
      restoreMap: () => Promise.resolve(mapInfo),
      suggestRelation: () => Promise.resolve(null),
      updateSettings: () => Promise.resolve(),
      startAgents: () => Promise.resolve(),
      getMapUsage: () => Promise.resolve({ total: 0, budget: 10, currency: 'EUR', items: [] }),
      getMyUsage: () => Promise.resolve({ total: 0, budget: 10, currency: 'EUR', items: [] }),
      listRuns: () => Promise.resolve([]),
      estimateRun: () => Promise.resolve({ low: 0.02, high: 0.09, currency: 'EUR' }),
      getSnapshot: () => Promise.resolve(snapshot()),
      getOperations: () => Promise.resolve({ operations: [], hasMore: false }),
      getMessages: () => Promise.resolve([]),
      listDocuments: () => Promise.resolve(documentList()),
      addFile: () => Promise.resolve(),
      addLink: () => Promise.resolve(),
      getDocumentText: () => Promise.reject(new Error('No text in this test.')),
      getDocumentFile: () => Promise.resolve(new Blob()),
      readDocumentAgain: () => Promise.resolve(),
      draftFromDocument: () => Promise.resolve(),
      deleteDocument: () => Promise.resolve(),
      exportMap: (_mapId, format) =>
        Promise.resolve({ content: new Blob(['file']), fileName: `Coffee bar.${format}` }),
      importMap: () => Promise.resolve(mapInfo),
      ...api,
    },
    connect: (_, listener) => {
      events = listener;
      return {
        start: () => undefined,
        stop: () => undefined,
        submit: (_clientOpId, _baseVersion, payload) => {
          submit(payload);
          return Promise.resolve();
        },
        sendMessage,
        sendTyping,
        startRun,
        stopRun,
      };
    },
  };
  return {
    backend,
    submit,
    sendMessage,
    sendTyping,
    startRun,
    stopRun,
    /** What the live connection reports. */
    events: () => {
      if (!events) {
        throw new Error('Nobody has connected yet.');
      }
      return events;
    },
  };
}

interface RoomContent {
  readonly map?: Partial<Snapshot>;
  readonly messages?: readonly ChatMessage[];
  readonly role?: MapRole;
  readonly api?: Partial<MapApi>;
}

/** An open map that has been loaded. */
export async function openTestRoom({ map, messages = [], role = 'Owner', api }: RoomContent = {}) {
  const server = fakeBackend({
    getSnapshot: () => Promise.resolve(snapshot(map)),
    getMessages: () => Promise.resolve(messages),
    ...api,
  });
  const room = createRoomSession(server.backend, { ...mapInfo, myRole: role }, true);
  server.events().onStatus('connected');
  server.events().onJoined({
    mapId: 'map',
    version: 0,
    myRole: role,
    presenceId: 'me',
    present: [],
    writing: null,
    team: idleTeam,
    settings,
    usage: { mapId: 'map', mapCost: 0.42, currency: 'EUR' },
    run: null,
  });
  await vi.waitUntil(() => room.map.getState().view !== null && !room.chat.getState().isLoading);
  return { room, ...server };
}

export function renderApp(content: ReactNode, backend: Backend) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <FluentProvider theme={lightTheme}>
      <AriaLiveAnnouncer>
        <QueryClientProvider client={queryClient}>
          <BackendContext value={backend}>{content}</BackendContext>
        </QueryClientProvider>
      </AriaLiveAnnouncer>
    </FluentProvider>,
  );
}

export async function renderInRoom(content: ReactNode, options: RoomContent = {}) {
  const opened = await openTestRoom(options);
  renderApp(
    <AgentsContext value={team}>
      <RoomContext value={opened.room}>{content}</RoomContext>
    </AgentsContext>,
    opened.backend,
  );
  return opened;
}
