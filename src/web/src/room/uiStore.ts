import { createStore, type StoreApi } from 'zustand/vanilla';
import type { ImageFormat } from '../export/mapImage';
import { nodeTypes, type NodeType, type Position, type SourceRef } from '../map/types';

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
}

export const noFilters: Filters = {
  types: new Set(nodeTypes),
  showAccepted: true,
  showSuggestions: true,
  hiddenAgents: new Set(),
};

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
  readonly notice: { readonly id: number; readonly text: string } | null;
  readonly uploads: readonly Upload[];
  /** The document that is open, and the source that somebody wants to see in it. */
  readonly openDocument: {
    readonly documentId: string;
    readonly source: SourceRef | null;
  } | null;
  /** Makes an image of the whole map; only while the canvas is there. */
  readonly takePicture: ((format: ImageFormat) => Promise<Blob>) | null;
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
  }));
}

/** Shows a short message at the top. */
export function notify(ui: UiStore, text: string): void {
  ui.setState(({ notice }) => ({ notice: { id: (notice?.id ?? 0) + 1, text } }));
}
