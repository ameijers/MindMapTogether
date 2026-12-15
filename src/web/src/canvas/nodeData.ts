import type { Placed } from '../map/layout';
import { nodeIdsOf } from '../map/rules';
import { branchOf, childrenOf, findNode, openChanges, type MapState } from '../map/state';
import { allAncestorsOf } from '../map/structure';
import type { ChatMessage, MapNode } from '../map/types';
import type { Filters } from '../room/uiStore';
import { progressOf } from '../tasks/tasks';
import { branchColor, branchNumbers, connectedTo } from './emphasis';

/** Everything that a node on the canvas shows, apart from selection and editing. */
export interface NodeData extends Record<string, unknown> {
  readonly node: MapNode;
  readonly isRoot: boolean;
  readonly side: Placed['side'];
  /** It has something below it, and is not itself the start of what is shown. */
  readonly canFold: boolean;
  /** Number of nodes that are folded away below this one. */
  readonly hidden: number;
  /** Risks further down the branch. */
  readonly risks: number;
  readonly messages: number;
  readonly lastMessageId: string | null;
  readonly changes: number;
  readonly isDimmed: boolean;
  /** Not connected to the selected node, so it steps back a little. */
  readonly isFaded: boolean;
  /** Found by the search. */
  readonly isMatch: boolean;
  /** The colour of its main branch, when branch colours are on. */
  readonly branchColor: string | null;
  /** Accepted actions further down, and how many of them are done. */
  readonly tasksDone: number;
  readonly tasksTotal: number;
}

/** What else changes the look of the nodes. */
export interface Emphasis {
  readonly selectedId: string | null;
  readonly matches: ReadonlySet<string>;
  readonly branchColors: boolean;
}

export const noEmphasis: Emphasis = { selectedId: null, matches: new Set(), branchColors: false };

export function matches(node: MapNode, filters: Filters): boolean {
  return (
    filters.types.has(node.type) &&
    (node.status === 'Proposed' ? filters.showSuggestions : filters.showAccepted) &&
    !(node.createdBy.kind === 'Agent' && filters.hiddenAgents.has(node.createdBy.id)) &&
    (filters.tags.size === 0 || node.tags.some((tag) => filters.tags.has(tag)))
  );
}

export function describeNodes(
  state: MapState,
  layout: ReadonlyMap<string, Placed>,
  collapsed: ReadonlySet<string>,
  filters: Filters,
  messages: readonly ChatMessage[],
  { selectedId, matches: found, branchColors }: Emphasis = noEmphasis,
): ReadonlyMap<string, NodeData> {
  // Selecting the central topic is about the whole map.
  const connected =
    selectedId === null || selectedId === state.rootNodeId ? null : connectedTo(state, selectedId);
  const branches = branchColors ? branchNumbers(state) : null;

  const risks = new Map<string, number>();
  for (const id of Object.keys(state.nodes)) {
    const node = findNode(state, id);
    if (node?.type === 'Risk') {
      for (const ancestor of allAncestorsOf(state, node)) {
        count(risks, ancestor.id);
      }
    }
  }

  const messageCounts = new Map<string, number>();
  const lastMessages = new Map<string, string>();
  for (const message of messages) {
    for (const id of new Set(message.linkedNodeIds)) {
      count(messageCounts, id);
      lastMessages.set(id, message.id);
    }
  }

  const changes = new Map<string, number>();
  for (const change of openChanges(state)) {
    for (const id of nodeIdsOf(change.payload)) {
      count(changes, id);
    }
  }

  const progress = progressOf(state);
  const result = new Map<string, NodeData>();
  for (const { id, side, parentId } of layout.values()) {
    const node = findNode(state, id);
    if (node) {
      const isRoot = id === state.rootNodeId;
      const canFold = parentId !== null && childrenOf(state, id).length > 0;
      result.set(id, {
        node,
        isRoot,
        side,
        canFold,
        hidden: canFold && collapsed.has(id) ? branchOf(state, node).length - 1 : 0,
        risks: risks.get(id) ?? 0,
        messages: messageCounts.get(id) ?? 0,
        lastMessageId: lastMessages.get(id) ?? null,
        changes: changes.get(id) ?? 0,
        isDimmed: !isRoot && !matches(node, filters),
        isFaded: connected !== null && !connected.has(id),
        isMatch: found.has(id),
        branchColor: node.status === 'Accepted' ? branchColor(branches?.get(id)) : null,
        tasksDone: progress.get(id)?.done ?? 0,
        tasksTotal: progress.get(id)?.total ?? 0,
      });
    }
  }
  return result;
}

function count(counts: Map<string, number>, id: string): void {
  counts.set(id, (counts.get(id) ?? 0) + 1);
}

export function isSameData(a: NodeData, b: NodeData): boolean {
  return Object.keys(a).every((key) => a[key] === b[key]);
}
