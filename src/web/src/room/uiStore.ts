import { createStore, type StoreApi } from 'zustand/vanilla';
import { readNodeInfo, readNoteLength, type NodeInfo, type NoteLength } from '../canvas/nodeInfo';
import type { ImageFormat } from '../export/mapImage';
import { nodeTypes, type NodeType, type Position, type SourceRef } from '../map/types';
import type { Timeline } from '../history/timeline';

export type RightTab = 'chat' | 'outcome' | 'suggestions' | 'activity';

/** A new node that has no text yet. The server hears about it when there is something to save. */
export interface DraftNode {
  readonly nodeId: string;
  readonly parentId: string;
  readonly beforeNodeId: string | null;
}

export interface Filters {
  readonly types: ReadonlySet<NodeType>;
  readonly showAccepted: boolean;
  readonly showSuggestions: boolean;
  /** The agents whose nodes are hidden. */
  readonly hiddenAgents: ReadonlySet<string>;
  /** Only nodes with one of these tags; empty for all nodes. */
  readonly tags: ReadonlySet<string>;
}

export const noFilters: Filters = {
  types: new Set(nodeTypes),
  showAccepted: true,
  showSuggestions: true,
  hiddenAgents: new Set(),
  tags: new Set(),
};

/** Where somebody types a new node or a new label. */
export type TypingPlace = 'canvas' | 'outline';

export interface Search {
  readonly query: string;
  /** The match that is shown, counted from 0. */
  readonly index: number;
}

export interface Composer {
  readonly text: string;
  readonly linkedNodeIds: readonly string[];
}

/** A file that is on its way to the server, or that did not get there. */
export interface Upload {
  readonly id: string;
  readonly title: string;
  readonly error: string | null;
}

/** What is on the screen for this person only. */
export interface UiState {
  readonly selectedNodeId: string | null;
  readonly selectedLinkId: string | null;
  readonly editingNodeId: string | null;
  readonly draft: DraftNode | null;
  readonly detailsNodeId: string | null;
  readonly collapsed: ReadonlySet<string>;
  readonly focusId: string | null;
  readonly filters: Filters;
  readonly highlighted: ReadonlySet<string>;
  readonly newLink: { readonly fromId: string; readonly toId: string } | null;
  /** The right-click menu of a node, at a place on the screen. */
  readonly nodeMenu: { readonly nodeId: string; readonly x: number; readonly y: number } | null;
  /** A link chosen from the menu waits for the node it goes to. */
  readonly linkFrom: string | null;
  /** A node that follows the pointer, with the place where it is now. */
  readonly dragged: { readonly nodeId: string; readonly position: Position } | null;
  readonly dropTargetId: string | null;
  readonly rightTab: RightTab;
  /** Only the suggestions of this run are shown; null for all of them. */
  readonly reviewedRunId: string | null;
  readonly isLeftOpen: boolean;
  readonly isRightOpen: boolean;
  readonly composer: Composer;
  /** Chat message to scroll to. */
  readonly messageToShow: string | null;
  /** Goes up by one every time the whole map should come into view. */
  readonly fitRequest: number;
  readonly notice: {
    readonly id: number;
    readonly text: string;
    readonly intent: NoticeIntent;
  } | null;
  readonly uploads: readonly Upload[];
  /** The document that is open, and the source that somebody wants to see in it. */
  readonly openDocument: {
    readonly documentId: string;
    readonly source: SourceRef | null;
  } | null;
  /** Makes an image of the whole map; only while the canvas is there. */
  readonly takePicture: ((format: ImageFormat) => Promise<Blob>) | null;
  readonly typingIn: TypingPlace;
  /** The search box over the canvas; null while it is closed. */
  readonly search: Search | null;
  /** Each main branch has its own colour. A personal choice, kept in the browser. */
  readonly branchColors: boolean;
  /** What node cards show besides their label. A personal choice, kept in the browser. */
  readonly nodeInfo: NodeInfo;
  /** How much of the notes cards show, when they show the notes. */
  readonly noteLength: NoteLength;
  /** The slide that is shown while somebody presents the map; null otherwise. */
  readonly slide: number | null;
  /** The history being played back; null otherwise. */
  readonly playback: Playback | null;
}

export const playbackSpeeds = [1, 4, 16] as const;

export interface Playback {
  /** The version of the map that is shown. */
  readonly version: number;
  readonly isPlaying: boolean;
  readonly speed: (typeof playbackSpeeds)[number];
  /** Null while the history is loading, or when it cannot be played back. */
  readonly timeline: Timeline | null;
}

export type UiStore = StoreApi<UiState>;

export function createUiStore(isWide: boolean): UiStore {
  return createStore<UiState>(() => ({
    selectedNodeId: null,
    selectedLinkId: null,
    editingNodeId: null,
    draft: null,
    detailsNodeId: null,
    collapsed: new Set(),
    focusId: null,
    filters: noFilters,
    highlighted: new Set(),
    newLink: null,
    nodeMenu: null,
    linkFrom: null,
    dragged: null,
    dropTargetId: null,
    rightTab: 'chat',
    reviewedRunId: null,
    isLeftOpen: isWide,
    isRightOpen: isWide,
    composer: { text: '', linkedNodeIds: [] },
    messageToShow: null,
    fitRequest: 0,
    notice: null,
    uploads: [],
    openDocument: null,
    takePicture: null,
    typingIn: 'canvas',
    search: null,
    branchColors: readBranchColors(),
    nodeInfo: readNodeInfo(),
    noteLength: readNoteLength(),
    slide: null,
    playback: null,
  }));
}

/** Whether a notice says something went wrong or something was done. */
export type NoticeIntent = 'warning' | 'success' | 'info';

/** Shows a short message at the top; by default a warning. */
export function notify(ui: UiStore, text: string, intent: NoticeIntent = 'warning'): void {
  ui.setState(({ notice }) => ({ notice: { id: (notice?.id ?? 0) + 1, text, intent } }));
}

const branchColorsKey = 'mindmap.branchColors';

function readBranchColors(): boolean {
  try {
    return localStorage.getItem(branchColorsKey) !== 'off';
  } catch {
    // Storage can be switched off; then the colours are on.
    return true;
  }
}

export function saveBranchColors(isOn: boolean): void {
  try {
    localStorage.setItem(branchColorsKey, isOn ? 'on' : 'off');
  } catch {
    // Then the choice lasts until the page is closed.
  }
}

export function isPresenting(state: UiState): boolean {
  return state.slide !== null;
}

/** Presenting and playing back are for looking only; nothing on the map changes meanwhile. */
export function isLookingOnly(state: UiState): boolean {
  return state.slide !== null || state.playback !== null;
}
