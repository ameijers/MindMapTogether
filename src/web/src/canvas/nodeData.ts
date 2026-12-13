import type { Placed } from '../map/layout';
import { nodeIdsOf } from '../map/rules';
import {
  ancestorsOf,
  branchOf,
  childrenOf,
  findNode,
  openChanges,
  type MapState,
} from '../map/state';
import type { ChatMessage, MapNode } from '../map/types';
import type { Filters } from '../room/uiStore';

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
}

export function matches(node: MapNode, filters: Filters): boolean {
  return (
    filters.types.has(node.type) &&
    (node.status === 'Proposed' ? filters.showSuggestions : filters.showAccepted) &&
    !(node.createdBy.kind === 'Agent' && filters.hiddenAgents.has(node.createdBy.id))
  );
}

export function describeNodes(
  state: MapState,
  layout: ReadonlyMap<string, Placed>,
  collapsed: ReadonlySet<string>,
  filters: Filters,
  messages: readonly ChatMessage[],
): ReadonlyMap<string, NodeData> {
  const risks = new Map<string, number>();
  for (const id of Object.keys(state.nodes)) {
    const node = findNode(state, id);
    if (node?.type === 'Risk') {
      for (const ancestor of ancestorsOf(state, node)) {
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
