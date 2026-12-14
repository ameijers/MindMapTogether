import { createStore, type StoreApi } from 'zustand/vanilla';
import type { Backend, ConnectionStatus } from '../api/backend';
import { createChatStore, type ChatStore } from '../chat/chatStore';
import { createMapStore, type MapStore } from '../map/mapStore';
import type { Actor, MapInfo, MapRole, Presence, TeamStatus } from '../map/types';
import { strings } from '../strings';
import { createActions, type Actions } from './actions';
import { createUiStore, notify, type UiStore } from './uiStore';

export interface LiveState {
  readonly status: ConnectionStatus;
  readonly role: MapRole;
  /** Everybody else who has this map open. */
  readonly others: readonly Presence[];
  /** Goes up every time the list of documents may have changed. */
  readonly documentsVersion: number;
  readonly team: TeamStatus;
  /** Whether the agents may search the internet for this map. */
  readonly webResearchEnabled: boolean;
}

const idle: TeamStatus = { activity: 'Idle', speaker: null, next: [], hasNothingToAdd: false };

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
  readonly start: () => void;
  readonly stop: () => void;
}

export function createRoomSession(backend: Backend, info: MapInfo, isWide: boolean): RoomSession {
  const ui = createUiStore(isWide);
  const live = createStore<LiveState>(() => ({
    status: 'connecting',
    role: info.myRole,
    others: [],
    documentsVersion: 0,
    team: idle,
    webResearchEnabled: info.settings.webResearchEnabled,
  }));

  // News about people can arrive before the answer that says who was there when we joined.
  let early: Presence[] = [];
  let earlyTeam: TeamStatus | null = null;

  const connection = backend.connect(info.id, {
    onStatus: (status) => {
      live.setState(status === 'connected' ? { status } : { status, others: [], team: idle });
      if (status !== 'connected') {
        early = [];
        earlyTeam = null;
      }
    },
    onJoined: (joined) => {
      live.setState(({ documentsVersion }) => ({
        role: joined.myRole,
        others: early.reduce(withPresence, joined.present),
        // We may have missed something.
        documentsVersion: documentsVersion + 1,
        team: earlyTeam ?? joined.team,
        webResearchEnabled: joined.webResearchEnabled,
      }));
      early = [];
      earlyTeam = null;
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
    onSettings: ({ webResearchEnabled }) => {
      live.setState({ webResearchEnabled });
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
    actions: createActions(map, ui, () => live.getState().role !== 'Viewer'),
    setTyping: (isTyping) => {
      if (live.getState().status === 'connected') {
        connection.sendTyping(isTyping);
      }
    },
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
