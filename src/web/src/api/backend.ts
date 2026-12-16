import { createContext, use } from 'react';
import type { AgentInfo } from '../agents/agents';
import type {
  Actor,
  ChatMessage,
  CostOverview,
  DocumentChange,
  DocumentList,
  DocumentText,
  ExportedFile,
  ExportFormat,
  JoinedMap,
  DeletedMap,
  MapInfo,
  MapSettings,
  MapSettingsChange,
  MapUsage,
  MessageDelta,
  NewChatMessage,
  NewMap,
  NewRun,
  Operation,
  OperationPage,
  OperationPayload,
  OperationRejection,
  Presence,
  RelationSuggestion,
  RunEstimate,
  Snapshot,
  TeamRun,
  TeamStatus,
} from '../map/types';

/** The REST part of the API (README section 14). */
export interface MapApi {
  readonly listAgents: () => Promise<readonly AgentInfo[]>;
  readonly listMaps: () => Promise<readonly MapInfo[]>;
  readonly getMap: (mapId: string) => Promise<MapInfo>;
  readonly createMap: (map: NewMap) => Promise<MapInfo>;
  readonly deleteMap: (mapId: string) => Promise<void>;
  /** The maps that this person deleted as their owner in the last 30 days, the latest first. */
  readonly listDeletedMaps: () => Promise<readonly DeletedMap[]>;
  /** Brings back a map without its documents. */
  readonly restoreMap: (mapId: string) => Promise<MapInfo>;
  /** Null when there is no suggestion: then people choose without help. */
  readonly suggestRelation: (
    mapId: string,
    fromId: string,
    toId: string,
  ) => Promise<RelationSuggestion | null>;
  /** Only for the owner, apart from the layout, which editors can change too. */
  readonly updateSettings: (mapId: string, change: Partial<MapSettings>) => Promise<void>;
  /** The agents start on a new map, with what people have put on it. */
  readonly startAgents: (mapId: string) => Promise<void>;
  /** What this map has cost. */
  readonly getMapUsage: (mapId: string) => Promise<CostOverview>;
  /** What this person has used this month, on all maps together. */
  readonly getMyUsage: () => Promise<CostOverview>;
  /** The latest first. */
  readonly listRuns: (mapId: string) => Promise<readonly TeamRun[]>;
  readonly estimateRun: (mapId: string, rounds: number) => Promise<RunEstimate>;
  readonly getSnapshot: (mapId: string) => Promise<Snapshot>;
  readonly getOperations: (mapId: string, since: number) => Promise<OperationPage>;
  readonly getMessages: (mapId: string, before?: string) => Promise<readonly ChatMessage[]>;
  readonly listDocuments: (mapId: string) => Promise<DocumentList>;
  readonly addFile: (mapId: string, file: File) => Promise<void>;
  readonly addLink: (mapId: string, url: string) => Promise<void>;
  readonly getDocumentText: (mapId: string, documentId: string) => Promise<DocumentText>;
  readonly getDocumentFile: (mapId: string, documentId: string) => Promise<Blob>;
  readonly readDocumentAgain: (mapId: string, documentId: string) => Promise<void>;
  /** Asks the Facilitator for first branches. They arrive as suggestions. */
  readonly draftFromDocument: (mapId: string, documentId: string) => Promise<void>;
  readonly deleteDocument: (mapId: string, documentId: string) => Promise<void>;
  /** Only what was accepted. A Word report can take a PNG of the map along. */
  readonly exportMap: (mapId: string, format: ExportFormat, image?: Blob) => Promise<ExportedFile>;
  /** A new map of this person, from a file that exportMap made as JSON. */
  readonly importMap: (file: File) => Promise<MapInfo>;
}

export type ConnectionStatus =
  /** The first attempt is under way. */
  | 'connecting'
  | 'connected'
  | 'reconnecting'
  /** The person has to sign in again before we can go on. */
  | 'signedOut'
  /** The map is gone, or no longer shared with this person. */
  | 'refused';

export interface MapEvents {
  readonly onStatus: (status: ConnectionStatus) => void;
  /** After every time the connection has joined the map, so also after a reconnect. */
  readonly onJoined: (joined: JoinedMap) => void;
  readonly onOperation: (operation: Operation) => void;
  readonly onRejected: (rejection: OperationRejection) => void;
  readonly onMessage: (message: ChatMessage) => void;
  readonly onMessageDelta: (delta: MessageDelta) => void;
  readonly onPresence: (presence: Presence) => void;
  readonly onDocument: (change: DocumentChange) => void;
  readonly onTeam: (team: TeamStatus) => void;
  readonly onSettings: (change: MapSettingsChange) => void;
  /** While the team works by itself, and once more when it is ready. */
  readonly onRun: (run: TeamRun) => void;
  readonly onUsage: (usage: MapUsage) => void;
}

/** The live part of the API: one map, for as long as it is open. */
export interface MapConnection {
  readonly start: () => void;
  readonly stop: () => void;
  readonly submit: (
    clientOpId: string,
    baseVersion: number,
    payload: OperationPayload,
  ) => Promise<void>;
  readonly sendMessage: (message: NewChatMessage) => Promise<ChatMessage>;
  readonly sendTyping: (isTyping: boolean) => void;
  readonly startRun: (run: NewRun) => Promise<TeamRun>;
  readonly stopRun: () => Promise<void>;
}

/** Everything outside the browser. The demo page has its own version, without a server. */
export interface Backend {
  readonly me: Actor;
  readonly api: MapApi;
  readonly connect: (mapId: string, events: MapEvents) => MapConnection;
  readonly signIn: () => void;
  readonly signOut: () => void;
}

export const BackendContext = createContext<Backend | null>(null);

export function useBackend(): Backend {
  const backend = use(BackendContext);
  if (!backend) {
    throw new Error('There is no BackendContext around this component.');
  }
  return backend;
}
