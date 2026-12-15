import type {
  MapLink,
  MapNode,
  OperationChanges,
  Outcome,
  Phase,
  ProposedChange,
  Snapshot,
} from './types';

type ById<T> = Readonly<Record<string, T>>;

/** Everything on a map at one version. Never changed, only replaced. */
export interface MapState {
  readonly mapId: string;
  readonly rootNodeId: string;
  readonly version: number;
  readonly phase: Phase;
  readonly nodes: ById<MapNode>;
  readonly links: ById<MapLink>;
  readonly proposedChanges: ById<ProposedChange>;
  readonly outcome: Outcome;
}

interface Item {
  readonly id: string;
}

export function withItems<T extends Item>(items: ById<T>, changed: readonly T[]): ById<T> {
  return changed.length === 0
    ? items
    : { ...items, ...Object.fromEntries(changed.map((item) => [item.id, item])) };
}

export function fromSnapshot(snapshot: Snapshot): MapState {
  return {
    mapId: snapshot.mapId,
    rootNodeId: snapshot.rootNodeId,
    version: snapshot.version,
    phase: snapshot.phase,
    nodes: withItems({}, snapshot.nodes),
    links: withItems({}, snapshot.edges),
    proposedChanges: withItems({}, snapshot.proposedChanges),
    outcome: snapshot.outcome,
  };
}

/** The result of an operation, as the server calculated it. */
export function withChanges(state: MapState, version: number, changes: OperationChanges): MapState {
  return {
    ...state,
    version,
    nodes: withItems(state.nodes, changes.nodes),
    links: withItems(state.links, changes.edges),
    proposedChanges: withItems(state.proposedChanges, changes.proposedChanges),
    phase: changes.phase ?? state.phase,
    outcome: changes.outcome ?? state.outcome,
  };
}

function isActive(item: { status: string; isDeleted: boolean }): boolean {
  return !item.isDeleted && item.status !== 'Rejected';
}

/** A node that is on the map: not deleted and not rejected. */
export function findNode(state: MapState, id: string): MapNode | undefined {
  const node = state.nodes[id];
  return node && isActive(node) ? node : undefined;
}

export function findLink(state: MapState, id: string): MapLink | undefined {
  const link = state.links[id];
  return link && isActive(link) ? link : undefined;
}

export function activeLinks(state: MapState): MapLink[] {
  return Object.values(state.links).filter(isActive);
}

const childrenCache = new WeakMap<ById<MapNode>, ReadonlyMap<string, readonly MapNode[]>>();

/** The nodes below each node, in display order. Calculated once for each set of nodes. */
function childrenByParent(nodes: ById<MapNode>): ReadonlyMap<string, readonly MapNode[]> {
  const cached = childrenCache.get(nodes);
  if (cached) {
    return cached;
  }

  const result = new Map<string, MapNode[]>();
  for (const node of Object.values(nodes)) {
    if (node.parentId !== null && isActive(node)) {
      const siblings = result.get(node.parentId);
      if (siblings) {
        siblings.push(node);
      } else {
        result.set(node.parentId, [node]);
      }
    }
  }

  for (const siblings of result.values()) {
    siblings.sort((a, b) => a.order - b.order || (a.id < b.id ? -1 : 1));
  }

  childrenCache.set(nodes, result);
  return result;
}

export function childrenOf(state: MapState, parentId: string): readonly MapNode[] {
  return childrenByParent(state.nodes).get(parentId) ?? [];
}

/** From the direct parent up to the central topic. */
export function ancestorsOf(state: MapState, node: MapNode): MapNode[] {
  const result: MapNode[] = [];
  let current = node.parentId === null ? undefined : state.nodes[node.parentId];
  while (current) {
    result.push(current);
    current = current.parentId === null ? undefined : state.nodes[current.parentId];
  }
  return result;
}

/** The node itself and everything below it. */
export function branchOf(state: MapState, node: MapNode): MapNode[] {
  const branch = [node];
  for (const item of branch) {
    branch.push(...childrenOf(state, item.id));
  }
  return branch;
}

export function openChanges(state: MapState): ProposedChange[] {
  return Object.values(state.proposedChanges)
    .filter((change) => change.status === 'Proposed')
    .sort((a, b) => a.seq - b.seq);
}

/** The map without suggestions, as it is shown in a presentation and in exports. */
export function acceptedOnly(state: MapState): MapState {
  const isAccepted = (item: { status: string }) => item.status === 'Accepted';
  return {
    ...state,
    nodes: Object.fromEntries(Object.entries(state.nodes).filter(([, node]) => isAccepted(node))),
    links: Object.fromEntries(Object.entries(state.links).filter(([, link]) => isAccepted(link))),
  };
}
