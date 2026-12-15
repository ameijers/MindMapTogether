import { branchOf, childrenOf, findNode, withItems, type MapState } from './state';
import type { MapNode, NodeGroup } from './types';

// Groups of children, and nodes that are under more than one node. A copy of the rules of the server
// (OperationRules.Structure.cs and MapQueries.cs), which always has the last word.

/** The same number as on the server (PayloadLimits.MaxExtraParents). */
export const maxExtraParents = 5;

/** The same number as on the server (PayloadLimits.MaxGroupMembers). */
export const maxGroupMembers = 50;

const orderGap = 1024;

export function extraParentsOf(node: MapNode): readonly string[] {
  return node.extraParentIds ?? [];
}

export function groupsOf(node: MapNode): readonly NodeGroup[] {
  return node.groups ?? [];
}

/** The group a node is in, among the groups of its home parent. */
export function groupOf(state: MapState, node: MapNode): NodeGroup | undefined {
  const parent = node.parentId === null ? undefined : state.nodes[node.parentId];
  return parent ? groupsOf(parent).find((group) => group.nodeIds.includes(node.id)) : undefined;
}

/** The group with this id, with the node that has it. */
export function findGroup(
  state: MapState,
  groupId: string,
): { readonly parent: MapNode; readonly group: NodeGroup } | undefined {
  for (const node of Object.values(state.nodes)) {
    const group = groupsOf(node).find((item) => item.id === groupId);
    if (group && findNode(state, node.id)) {
      return { parent: node, group };
    }
  }
  return undefined;
}

/** The nodes that a node is also under, that are on the map. */
export function extraParentNodesOf(state: MapState, node: MapNode): MapNode[] {
  return extraParentsOf(node)
    .map((id) => findNode(state, id))
    .filter((parent): parent is MapNode => parent !== undefined);
}

/** The nodes that are also under this node, besides their home parent. */
export function extraChildrenOf(state: MapState, parentId: string): MapNode[] {
  return Object.values(state.nodes)
    .filter((node) => extraParentsOf(node).includes(parentId) && findNode(state, node.id))
    .sort((a, b) => (a.label < b.label ? -1 : a.label > b.label ? 1 : 0));
}

/** Whether a node is the given node or below it, through home parents and extra parents alike. */
export function isAtOrBelow(state: MapState, nodeId: string, ancestorId: string): boolean {
  const seen = new Set<string>();
  const queue = [nodeId];
  for (let id = queue.shift(); id !== undefined; id = queue.shift()) {
    if (id === ancestorId) {
      return true;
    }
    const node = seen.has(id) ? undefined : findNode(state, id);
    seen.add(id);
    if (node) {
      queue.push(...(node.parentId === null ? [] : [node.parentId]), ...extraParentsOf(node));
    }
  }
  return false;
}

/** Whether a node may also go under another node, as the server checks for AddParent. */
export function canAddParent(state: MapState, nodeId: string, parentId: string): boolean {
  const node = findNode(state, nodeId);
  const parent = findNode(state, parentId);
  return (
    nodeId !== state.rootNodeId &&
    node?.status === 'Accepted' &&
    parent?.status === 'Accepted' &&
    parent.id !== node.parentId &&
    !extraParentsOf(node).includes(parent.id) &&
    extraParentsOf(node).length < maxExtraParents &&
    !isAtOrBelow(state, parent.id, node.id)
  );
}

/** Whether these nodes can form a group: accepted children of the same node. */
export function canGroup(state: MapState, parentId: string, nodeIds: readonly string[]): boolean {
  return (
    nodeIds.length > 0 &&
    nodeIds.length <= maxGroupMembers &&
    nodeIds.every((id) => {
      const node = findNode(state, id);
      return node?.status === 'Accepted' && node.parentId === parentId;
    })
  );
}

export function setGroup(state: MapState, parentId: string, group: NodeGroup): MapState {
  const parent = findNode(state, parentId);
  const label = group.label.trim();
  const nodeIds = [...new Set(group.nodeIds)];
  if (
    !parent ||
    !label ||
    !canGroup(state, parentId, nodeIds) ||
    Object.values(state.nodes).some(
      (node) => node.id !== parentId && groupsOf(node).some((other) => other.id === group.id),
    )
  ) {
    return state;
  }

  const next: NodeGroup = { ...group, label, nodeIds };
  const members = new Set(nodeIds);
  const groups = groupsOf(parent).map((other) =>
    other.id === next.id
      ? next
      : { ...other, nodeIds: other.nodeIds.filter((id) => !members.has(id)) },
  );
  if (!groups.some((other) => other.id === next.id)) {
    groups.push(next);
  }
  return withNode(state, { ...parent, groups });
}

export function deleteGroup(state: MapState, parentId: string, groupId: string): MapState {
  const parent = findNode(state, parentId);
  const groups = parent ? groupsOf(parent) : [];
  return parent && groups.some((group) => group.id === groupId)
    ? withNode(state, {
        ...parent,
        groups: nullIfEmpty(groups.filter((group) => group.id !== groupId)),
      })
    : state;
}

export function addParent(state: MapState, nodeId: string, parentId: string): MapState {
  const node = findNode(state, nodeId);
  return node && canAddParent(state, nodeId, parentId)
    ? withNode(state, { ...node, extraParentIds: [...extraParentsOf(node), parentId] })
    : state;
}

export function removeParent(state: MapState, nodeId: string, parentId: string): MapState {
  const node = findNode(state, nodeId);
  return node && extraParentsOf(node).includes(parentId)
    ? withNode(state, {
        ...node,
        extraParentIds: nullIfEmpty(extraParentsOf(node).filter((id) => id !== parentId)),
      })
    : state;
}

/**
 * The nodes of a branch that is being deleted that also belong somewhere outside it. They move to
 * their first such extra parent, with everything below them, instead of being deleted.
 */
export function reroute(
  state: MapState,
  deleted: MapNode,
  branch: readonly MapNode[],
): { readonly state: MapState; readonly branch: MapNode[] } {
  const doomed = new Set(branch.map((node) => node.id));
  let rescued = true;
  while (rescued) {
    rescued = false;
    for (const node of branch) {
      const current = state.nodes[node.id];
      if (!current || current.id === deleted.id || !doomed.has(current.id)) {
        continue;
      }
      const newHome = extraParentsOf(current).find(
        (id) => !doomed.has(id) && findNode(state, id) !== undefined,
      );
      if (newHome === undefined) {
        continue;
      }
      const orders = childrenOf(state, newHome).map((child) => child.order);
      state = withNode(state, {
        ...current,
        parentId: newHome,
        order: Math.max(-orderGap, ...orders) + orderGap,
        extraParentIds: nullIfEmpty(extraParentsOf(current).filter((id) => id !== newHome)),
      });
      const moved = state.nodes[current.id];
      if (moved) {
        for (const item of branchOf(state, moved)) {
          doomed.delete(item.id);
        }
      }
      rescued = true;
    }
  }
  return { state, branch: branch.filter((node) => doomed.has(node.id)) };
}

/**
 * Keeps groups and extra parents in line with the tree after any change, the same as the server:
 * members that moved away or are gone leave their group, empty groups go, and an extra parent that is
 * gone, became the home parent or would make a loop is dropped.
 */
export function tidy(state: MapState): MapState {
  const nodes = Object.values(state.nodes)
    .filter((node) => findNode(state, node.id) && (node.extraParentIds || node.groups))
    .sort((a, b) => (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));
  for (const node of nodes) {
    const current = state.nodes[node.id];
    if (!current) {
      continue;
    }
    const extraParentIds = tidyExtraParents(state, current);
    const groups = tidyGroups(state, current);
    if (
      !sameList(extraParentIds, current.extraParentIds ?? null) ||
      !sameGroups(groups, current.groups ?? null)
    ) {
      state = withNode(state, { ...current, extraParentIds, groups });
    }
  }
  return state;
}

function tidyExtraParents(state: MapState, node: MapNode): string[] | null {
  const kept: string[] = [];
  for (const id of extraParentsOf(node)) {
    if (
      kept.length >= maxExtraParents ||
      id === node.id ||
      id === node.parentId ||
      kept.includes(id) ||
      !findNode(state, id)
    ) {
      continue;
    }
    // Checked against what is kept so far, so that the outcome does not depend on luck.
    const trial = withNode(state, { ...node, extraParentIds: [...kept] });
    if (!isAtOrBelow(trial, id, node.id)) {
      kept.push(id);
    }
  }
  return nullIfEmpty(kept);
}

function tidyGroups(state: MapState, node: MapNode): NodeGroup[] | null {
  const taken = new Set<string>();
  const groups: NodeGroup[] = [];
  for (const group of groupsOf(node)) {
    const members = group.nodeIds.filter((id) => {
      const member = findNode(state, id);
      const keep = member?.status === 'Accepted' && member.parentId === node.id && !taken.has(id);
      if (keep) {
        taken.add(id);
      }
      return keep;
    });
    if (members.length > 0) {
      groups.push(sameList(members, group.nodeIds) ? group : { ...group, nodeIds: members });
    }
  }
  return nullIfEmpty(groups);
}

function sameList<T>(left: readonly T[] | null, right: readonly T[] | null): boolean {
  return left === null
    ? right === null
    : right !== null && left.length === right.length && left.every((item, i) => item === right[i]);
}

function sameGroups(
  left: readonly NodeGroup[] | null,
  right: readonly NodeGroup[] | null,
): boolean {
  return left === null
    ? right === null
    : right !== null &&
        left.length === right.length &&
        left.every((group, i) => {
          const other = right[i];
          return (
            other !== undefined &&
            group.id === other.id &&
            group.label === other.label &&
            group.color === other.color &&
            sameList(group.nodeIds, other.nodeIds)
          );
        });
}

function nullIfEmpty<T>(items: readonly T[]): T[] | null {
  return items.length === 0 ? null : [...items];
}

function withNode(state: MapState, node: MapNode): MapState {
  return { ...state, nodes: withItems(state.nodes, [node]) };
}

/**
 * The children of a node in display order, with the members of each group next to each other at
 * the place of the first one, as the canvas, the outline and the exports show them.
 */
export function childrenInGroups(state: MapState, parentId: string): readonly MapNode[] {
  const children = childrenOf(state, parentId);
  const parent = state.nodes[parentId];
  const groups = parent ? groupsOf(parent) : [];
  if (groups.length === 0) {
    return children;
  }
  const groupIdOf = new Map<string, string>();
  for (const group of groups) {
    for (const id of group.nodeIds) {
      if (!groupIdOf.has(id)) {
        groupIdOf.set(id, group.id);
      }
    }
  }
  const firstPlace = new Map<string, number>();
  children.forEach((child, index) => {
    const groupId = groupIdOf.get(child.id);
    if (groupId !== undefined && !firstPlace.has(groupId)) {
      firstPlace.set(groupId, index);
    }
  });
  const placeOf = (child: MapNode, index: number) => {
    const groupId = groupIdOf.get(child.id);
    return groupId === undefined ? index : (firstPlace.get(groupId) ?? index);
  };
  return children
    .map((child, index) => ({ child, index, place: placeOf(child, index) }))
    .sort((a, b) => a.place - b.place || a.index - b.index)
    .map((item) => item.child);
}

/** Every node above this one, through home parents and extra parents alike, each once. */
export function allAncestorsOf(state: MapState, node: MapNode): MapNode[] {
  const seen = new Set<string>([node.id]);
  const result: MapNode[] = [];
  const queue = [node];
  for (let current = queue.shift(); current; current = queue.shift()) {
    const parentIds = [
      ...(current.parentId === null ? [] : [current.parentId]),
      ...extraParentsOf(current),
    ];
    for (const id of parentIds) {
      const parent = seen.has(id) ? undefined : state.nodes[id];
      seen.add(id);
      if (parent && (parent.id === current.parentId || findNode(state, id))) {
        result.push(parent);
        queue.push(parent);
      }
    }
  }
  return result;
}

/** The node and everything below it, also through nodes that are under it as an extra parent. */
export function allBelow(state: MapState, node: MapNode): MapNode[] {
  const seen = new Set<string>([node.id]);
  const result = [node];
  for (const current of result) {
    for (const child of [...childrenOf(state, current.id), ...extraChildrenOf(state, current.id)]) {
      if (!seen.has(child.id)) {
        seen.add(child.id);
        result.push(child);
      }
    }
  }
  return result;
}
