import { withItem, withoutItem, withSummary } from './outcome';
import {
  activeLinks,
  ancestorsOf,
  branchOf,
  childrenOf,
  findLink,
  findNode,
  withItems,
  type MapState,
} from './state';
import {
  addParent,
  deleteGroup,
  extraParentsOf,
  isAtOrBelow,
  removeParent,
  reroute,
  setGroup,
  tidy,
} from './structure';
import type {
  Actor,
  MapLink,
  MapNode,
  NodeStyle,
  NodeTask,
  OperationPayload,
  Outcome,
} from './types';

/** Space between siblings. The same number as on the server (OperationRules.Nodes.cs). */
const orderGap = 1024;

/**
 * Predicts what an operation of a person will do, so that it can be shown before the server answers.
 * A copy of the most used rules of the server, which always has the last word. Returns the same state
 * when the operation isn't possible, or when it is better to wait for the server (merge, undo, runs).
 */
export function predict(state: MapState, payload: OperationPayload, actor: Actor): MapState {
  const next = perform(state, payload, actor);
  // Groups and extra parents follow the tree, as on the server.
  return next === state ? state : tidy(next);
}

function perform(state: MapState, payload: OperationPayload, actor: Actor): MapState {
  switch (payload.kind) {
    case 'AddNode': {
      const parent = findNode(state, payload.parentId);
      const label = payload.label.trim();
      if (parent?.status !== 'Accepted' || !label || state.nodes[payload.nodeId]) {
        return state;
      }
      const room = makeRoom(state, parent.id, payload.beforeNodeId ?? null, null);
      return withNodes(room.state, [
        {
          id: payload.nodeId,
          mapId: state.mapId,
          parentId: parent.id,
          label,
          body: textOrNull(payload.body),
          type: payload.nodeType ?? 'Idea',
          status: 'Accepted',
          createdBy: actor,
          sources: payload.sources ?? [],
          priority: payload.priority ?? null,
          manualPosition: null,
          order: room.order,
          tags: payload.tags ?? [],
          runId: null,
          isDeleted: false,
        },
      ]);
    }

    case 'UpdateNode':
      return changeNode(state, payload.nodeId, (node) => ({
        ...node,
        label: payload.label?.trim() ?? node.label,
        // Null means "leave as it is"; an empty text clears it.
        body: payload.body == null ? node.body : textOrNull(payload.body),
        type: payload.nodeType ?? node.type,
        sources: payload.sources ?? node.sources,
        tags: payload.tags ?? node.tags,
      }));

    case 'MoveNode': {
      const node = findNode(state, payload.nodeId);
      const parent = findNode(state, payload.newParentId);
      if (!node || !parent || !canMove(state, node, parent)) {
        return state;
      }
      const room = makeRoom(state, parent.id, payload.beforeNodeId ?? null, node.id);
      const extras = extraParentsOf(node);
      return withNodes(room.state, [
        {
          ...node,
          parentId: parent.id,
          order: room.order,
          // Moving it to a node that it was also under makes that its only place there.
          extraParentIds: extras.includes(parent.id)
            ? nullIfEmpty(extras.filter((id) => id !== parent.id))
            : (node.extraParentIds ?? null),
        },
      ]);
    }

    case 'SetNodePosition':
      return changeNode(state, payload.nodeId, (node) => ({
        ...node,
        manualPosition: payload.position,
      }));

    case 'SetPriority':
      return changeNode(state, payload.nodeId, (node) => ({ ...node, priority: payload.priority }));

    case 'AddNodes': {
      // All or nothing, like on the server.
      let next = state;
      for (const node of payload.nodes) {
        const after = predict(
          next,
          {
            kind: 'AddNode',
            nodeId: node.nodeId,
            parentId: node.parentId ?? payload.parentId,
            label: node.label,
            nodeType: node.nodeType,
            beforeNodeId: node.parentId === null ? payload.beforeNodeId : null,
          },
          actor,
        );
        if (after === next) {
          return state;
        }
        next = after;
      }
      return next;
    }

    case 'SetTask': {
      const node = findNode(state, payload.nodeId);
      return node?.type === 'Action'
        ? withNodes(state, [{ ...node, task: cleanTask(payload.task) }])
        : state;
    }

    case 'SetStyle': {
      const node = findNode(state, payload.nodeId);
      return node ? withNodes(state, [{ ...node, style: cleanStyle(payload.style) }]) : state;
    }

    case 'DeleteNode': {
      const node = findNode(state, payload.nodeId);
      if (!node || node.id === state.rootNodeId) {
        return state;
      }
      // Nodes that are also under a node outside the branch move there instead of going.
      const rerouted = reroute(state, node, branchOf(state, node));
      const branch = rerouted.branch.map((item) => rerouted.state.nodes[item.id] ?? item);
      return discardOrphans(
        withLinks(
          withNodes(
            rerouted.state,
            branch.map((item) => ({ ...item, isDeleted: true })),
          ),
          linksOf(rerouted.state, branch).map((link) => ({ ...link, isDeleted: true })),
        ),
      );
    }

    case 'SetGroup':
      return setGroup(state, payload.parentId, {
        id: payload.groupId,
        label: payload.label,
        color: payload.color,
        nodeIds: payload.nodeIds,
      });

    case 'DeleteGroup':
      return deleteGroup(state, payload.parentId, payload.groupId);

    case 'AddParent':
      return addParent(state, payload.nodeId, payload.parentId);

    case 'RemoveParent':
      return removeParent(state, payload.nodeId, payload.parentId);

    case 'AddEdge': {
      const link: MapLink = {
        id: payload.edgeId,
        mapId: state.mapId,
        fromId: payload.fromId,
        toId: payload.toId,
        relation: payload.relation,
        status: 'Accepted',
        createdBy: actor,
        runId: null,
        isDeleted: false,
      };
      return canLink(state, link.fromId, link.toId) &&
        !hasLink(state, link.fromId, link.toId, link.relation)
        ? withLinks(state, [link])
        : state;
    }

    case 'DeleteEdge': {
      const link = findLink(state, payload.edgeId);
      return link ? discardOrphans(withLinks(state, [{ ...link, isDeleted: true }])) : state;
    }

    case 'AcceptSuggestion':
      return accept(state, payload.suggestionId, actor);

    case 'RejectSuggestion':
      return reject(state, payload.suggestionId);

    case 'SetPhase':
      return withoutPhaseSuggestions({ ...state, phase: payload.phase });

    case 'UpdateOutcome':
      return payload.summary == null
        ? state
        : { ...state, outcome: withSummary(state.outcome, payload.summary, actor) };

    case 'SetOutcomeItem':
      return changeOutcome(state, withItem(state.outcome, payload, actor));

    case 'RemoveOutcomeItem':
      return changeOutcome(state, withoutItem(state.outcome, payload.section, payload.itemId));

    default:
      return state;
  }
}

export function canMove(state: MapState, node: MapNode, parent: MapNode): boolean {
  return (
    node.id !== state.rootNodeId &&
    !isAtOrBelow(state, parent.id, node.id) &&
    !(node.status === 'Accepted' && parent.status === 'Proposed')
  );
}

export function canLink(state: MapState, fromId: string, toId: string): boolean {
  return (
    fromId !== toId &&
    findNode(state, fromId)?.status === 'Accepted' &&
    findNode(state, toId)?.status === 'Accepted'
  );
}

export function hasLink(
  state: MapState,
  fromId: string,
  toId: string,
  relation: MapLink['relation'],
): boolean {
  return activeLinks(state).some(
    (link) => link.fromId === fromId && link.toId === toId && link.relation === relation,
  );
}

function accept(state: MapState, id: string, actor: Actor): MapState {
  const node = findNode(state, id);
  if (node) {
    return acceptWithAncestors(state, node);
  }

  const link = findLink(state, id);
  if (link) {
    return canLink(state, link.fromId, link.toId)
      ? withLinks(state, [{ ...link, status: 'Accepted' }])
      : state;
  }

  const change = state.proposedChanges[id];
  if (change?.status !== 'Proposed') {
    return state;
  }
  // Accepting a move into a suggested group accepts the group as well.
  const group =
    change.payload.kind === 'MoveNode' ? findNode(state, change.payload.newParentId) : undefined;
  const ready = group ? acceptWithAncestors(state, group) : state;
  const accepted = {
    ...ready,
    proposedChanges: withItems(ready.proposedChanges, [{ ...change, status: 'Accepted' as const }]),
  };
  const result = predict(accepted, change.payload, actor);
  return result === accepted ? state : result;
}

/** The ghosts above it too: an accepted node cannot hang from a ghost. */
function acceptWithAncestors(state: MapState, node: MapNode): MapState {
  return withNodes(
    state,
    [node, ...ancestorsOf(state, node)]
      .filter((item) => item.status === 'Proposed')
      .map((item) => ({ ...item, status: 'Accepted' as const })),
  );
}

/** Somebody has chosen a phase, so other suggestions about it are no longer useful. */
function withoutPhaseSuggestions(state: MapState): MapState {
  const open = Object.values(state.proposedChanges).filter(
    (change) => change.status === 'Proposed' && change.payload.kind === 'SetPhase',
  );
  return {
    ...state,
    proposedChanges: withItems(
      state.proposedChanges,
      open.map((change) => ({ ...change, status: 'Rejected' as const })),
    ),
  };
}

function changeOutcome(state: MapState, outcome: Outcome): MapState {
  return outcome === state.outcome ? state : { ...state, outcome };
}

function reject(state: MapState, id: string): MapState {
  const node = findNode(state, id);
  if (node?.status === 'Proposed') {
    // Everything below a ghost is a ghost as well.
    const branch = branchOf(state, node);
    return discardOrphans(
      withLinks(
        withNodes(
          state,
          branch.map((item) => ({ ...item, status: 'Rejected' as const })),
        ),
        linksOf(state, branch).map((link) => ({ ...link, status: 'Rejected' as const })),
      ),
    );
  }

  const link = findLink(state, id);
  if (link?.status === 'Proposed') {
    return discardOrphans(withLinks(state, [{ ...link, status: 'Rejected' }]));
  }

  const change = state.proposedChanges[id];
  return change?.status === 'Proposed'
    ? {
        ...state,
        proposedChanges: withItems(state.proposedChanges, [{ ...change, status: 'Rejected' }]),
      }
    : state;
}

/** Rejects open proposals about items that are no longer on the map. */
function discardOrphans(state: MapState): MapState {
  const orphans = Object.values(state.proposedChanges).filter(
    (change) =>
      change.status === 'Proposed' &&
      !(
        nodeIdsOf(change.payload).every((id) => findNode(state, id)) &&
        (change.payload.kind !== 'DeleteEdge' || findLink(state, change.payload.edgeId))
      ),
  );
  return orphans.length === 0
    ? state
    : {
        ...state,
        proposedChanges: withItems(
          state.proposedChanges,
          orphans.map((change) => ({ ...change, status: 'Rejected' as const })),
        ),
      };
}

/** The existing nodes that an operation is about. */
export function nodeIdsOf(payload: OperationPayload): readonly string[] {
  switch (payload.kind) {
    case 'UpdateNode':
    case 'SetNodePosition':
    case 'SetPriority':
    case 'SetTask':
    case 'SetStyle':
    case 'DeleteNode':
      return [payload.nodeId];
    case 'AddNodes':
      return [payload.parentId];
    case 'MoveNode':
      return [payload.nodeId, payload.newParentId];
    case 'SetGroup':
      return [payload.parentId, ...payload.nodeIds];
    case 'DeleteGroup':
      return [payload.parentId];
    case 'AddParent':
    case 'RemoveParent':
      return [payload.nodeId, payload.parentId];
    case 'MergeNodes':
      return payload.nodeIds;
    default:
      return [];
  }
}

function makeRoom(
  state: MapState,
  parentId: string,
  beforeNodeId: string | null,
  movingNodeId: string | null,
): { state: MapState; order: number } {
  const siblings = childrenOf(state, parentId).filter((node) => node.id !== movingNodeId);
  const index = siblings.findIndex((node) => node.id === beforeNodeId);
  const last = siblings.at(-1);
  if (!last) {
    return { state, order: 0 };
  }

  const next = siblings[index];
  if (!next) {
    return { state, order: last.order + orderGap };
  }

  const previous = siblings[index - 1];
  if (!previous) {
    return { state, order: next.order - orderGap };
  }

  if (next.order - previous.order > 1) {
    return { state, order: previous.order + Math.floor((next.order - previous.order) / 2) };
  }

  const spread = siblings.map((node, i) => ({
    ...node,
    order: (i < index ? i : i + 1) * orderGap,
  }));
  return { state: withNodes(state, spread), order: index * orderGap };
}

function changeNode(state: MapState, id: string, change: (node: MapNode) => MapNode): MapState {
  const node = findNode(state, id);
  return node ? withNodes(state, [change(node)]) : state;
}

function withNodes(state: MapState, nodes: readonly MapNode[]): MapState {
  return { ...state, nodes: withItems(state.nodes, nodes) };
}

function withLinks(state: MapState, links: readonly MapLink[]): MapState {
  return { ...state, links: withItems(state.links, links) };
}

function linksOf(state: MapState, nodes: readonly MapNode[]): MapLink[] {
  const ids = new Set(nodes.map((node) => node.id));
  return activeLinks(state).filter((link) => ids.has(link.fromId) || ids.has(link.toId));
}

/** The same as the server: an owner without text is no owner, and an empty task is none. */
export function cleanTask(task: NodeTask | null): NodeTask | null {
  if (!task) {
    return null;
  }
  const owner = task.owner?.trim() || null;
  return !task.done && !owner && !task.dueDate ? null : { ...task, owner };
}

/** The same as the server: a style without anything in it is the standard look. */
export function cleanStyle(style: NodeStyle | null): NodeStyle | null {
  return style && (style.color || style.icon || style.shape) ? style : null;
}

function nullIfEmpty<T>(items: readonly T[]): T[] | null {
  return items.length === 0 ? null : [...items];
}

function textOrNull(text: string | null | undefined): string | null {
  return text?.trim() ? text : null;
}
