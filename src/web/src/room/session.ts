import { createStore, type StoreApi } from 'zustand/vanilla';
import type { Backend, ConnectionStatus } from '../api/backend';
import { createChatStore, type ChatStore } from '../chat/chatStore';
import { createMapStore, type MapStore } from '../map/mapStore';
import type {
  Actor,
  MapInfo,
  MapRole,
  MapSettings,
  MapUsage,
  NewRun,
  Presence,
  TeamRun,
  TeamStatus,
} from '../map/types';
import { strings } from '../strings';
import { createActions, type Actions } from './actions';
import { createUiStore, isLookingOnly, notify, type UiStore } from './uiStore';

export interface LiveState {
  readonly status: ConnectionStatus;
  readonly role: MapRole;
  /** Everybody else who has this map open. */
  readonly others: readonly Presence[];
  /** Goes up every time we join the map. What is not sent by itself has to be loaded again then. */
  readonly joins: number;
  /** Goes up every time the list of documents may have changed. */
  readonly documentsVersion: number;
  readonly team: TeamStatus;
  readonly settings: MapSettings;
  /** Null until we know it. */
  readonly usage: MapUsage | null;
  /** The last run of the team that we heard of; see runningOn. */
  readonly run: TeamRun | null;
}

const idle: TeamStatus = { activity: 'Idle', speaker: null, next: [], hasNothingToAdd: false };

/** What the team is doing by itself now. */
export const runningOn = ({ run }: LiveState): TeamRun | null =>
  run?.status === 'Running' ? run : null;

/** Everything that belongs to one open map. */
export interface RoomSession {
  readonly info: MapInfo;
  readonly me: Actor;
  readonly map: MapStore;
  readonly chat: ChatStore;
  readonly ui: UiStore;
  readonly live: StoreApi<LiveState>;
  readonly actions: Actions;
  readonly setTyping: (isTyping: boolean) => void;
  readonly startRun: (run: NewRun) => Promise<void>;
  readonly stopRun: () => Promise<void>;
  readonly start: () => void;
  readonly stop: () => void;
}

export function createRoomSession(backend: Backend, info: MapInfo, isWide: boolean): RoomSession {
  const ui = createUiStore(isWide);
  const live = createStore<LiveState>(() => ({
    status: 'connecting',
    role: info.myRole,
    others: [],
    joins: 0,
    documentsVersion: 0,
    team: idle,
    settings: info.settings,
    usage: null,
    run: null,
  }));

  // News about people can arrive before the answer that says who was there when we joined.
  let early: Presence[] = [];
  let earlyTeam: TeamStatus | null = null;
  let earlyRun: TeamRun | null = null;

  const connection = backend.connect(info.id, {
    onStatus: (status) => {
      live.setState(status === 'connected' ? { status } : { status, others: [], team: idle });
      if (status !== 'connected') {
        early = [];
        earlyTeam = null;
        earlyRun = null;
      }
    },
    onJoined: (joined) => {
      live.setState(({ joins, documentsVersion }) => ({
        role: joined.myRole,
        others: early.reduce(withPresence, joined.present),
        // We may have missed something.
        joins: joins + 1,
        documentsVersion: documentsVersion + 1,
        team: earlyTeam ?? joined.team,
        settings: joined.settings,
        usage: joined.usage,
        run: earlyRun ?? joined.run,
      }));
      early = [];
      earlyTeam = null;
      earlyRun = null;
      void map.connected();
      void chat.connected(joined.writing);
    },
    onOperation: (operation) => {
      map.receive(operation);
    },
    onRejected: (rejection) => {
      map.receiveRejection(rejection);
    },
    onMessage: (message) => {
      chat.receive(message);
    },
    onMessageDelta: (delta) => {
      chat.receiveDelta(delta);
    },
    onPresence: (presence) => {
      if (live.getState().status !== 'connected') {
        early.push(presence);
        return;
      }
      live.setState(({ others }) => ({ others: withPresence(others, presence) }));
    },
    onTeam: (team) => {
      if (live.getState().status !== 'connected') {
        earlyTeam = team;
        return;
      }
      live.setState({ team });
    },
    onSettings: (settings) => {
      live.setState({ settings });
    },
    onRun: (run) => {
      if (live.getState().status !== 'connected') {
        earlyRun = run;
        return;
      }
      live.setState({ run });
    },
    onUsage: (usage) => {
      live.setState({ usage });
    },
    onDocument: () => {
      live.setState(({ documentsVersion }) => ({ documentsVersion: documentsVersion + 1 }));
    },
  });

  const map = createMapStore({
    me: backend.me,
    send: (operation, baseVersion) =>
      connection.submit(operation.clientOpId, baseVersion, operation.payload),
    fetchOperations: (since) => backend.api.getOperations(info.id, since),
    fetchSnapshot: () => backend.api.getSnapshot(info.id),
    onRejected: (_, rejection) => {
      notify(ui, strings.room.rejected(rejection.message));
    },
  });

  const chat = createChatStore({
    send: (message) => connection.sendMessage(message),
    fetchMessages: (before) => backend.api.getMessages(info.id, before),
  });

  return {
    info,
    me: backend.me,
    map,
    chat,
    ui,
    live,
    actions: createActions(
      map,
      ui,
      () => live.getState().role !== 'Viewer' && !isLookingOnly(ui.getState()),
    ),
    setTyping: (isTyping) => {
      if (live.getState().status === 'connected') {
        connection.sendTyping(isTyping);
      }
    },
    startRun: async (newRun) => {
      const run = await connection.startRun(newRun);
      // The first news about it can be here before the answer.
      live.setState((state) => (state.run?.id === run.id ? {} : { run }));
    },
    stopRun: () => connection.stopRun(),
    start: connection.start,
    stop: () => {
      connection.stop();
      map.dispose();
    },
  };
}

function withPresence(others: readonly Presence[], presence: Presence): readonly Presence[] {
  const rest = others.filter((other) => other.presenceId !== presence.presenceId);
  return presence.isOnline ? [...rest, presence] : rest;
}
