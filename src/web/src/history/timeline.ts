import { withChanges, type MapState } from '../map/state';
import type { Operation, OperationChanges } from '../map/types';

/** Every version of a map that can be played back, from the oldest that is known to now. */
export interface Timeline {
  /** The version before the first operation. An imported map starts with everything on it. */
  readonly start: number;
  readonly end: number;
  /** In order: the one at index i made version start + i + 1. */
  readonly operations: readonly Operation[];
  /** Some versions, ready to go on from. */
  readonly checkpoints: ReadonlyMap<number, MapState>;
}

const checkpointEvery = 25;

/**
 * Walks back from the map as it is now, undoing one operation after the other with what the items were
 * before it. Returns null when the log does not lead to this version, or comes from before the server
 * kept that.
 */
export function buildTimeline(current: MapState, log: readonly Operation[]): Timeline | null {
  const operations = log.filter((operation) => operation.seq <= current.version);
  const start = current.version - operations.length;
  if (
    operations.some((operation, i) => operation.seq !== start + i + 1 || !operation.before) ||
    start < 0
  ) {
    return null;
  }

  const checkpoints = new Map<number, MapState>([[current.version, current]]);
  let state = current;
  for (let i = operations.length - 1; i >= 0; i--) {
    const operation = operations[i];
    if (operation?.before) {
      state = revert(state, operation.seq - 1, operation.changes, operation.before);
    }
    if (state.version === start || state.version % checkpointEvery === 0) {
      checkpoints.set(state.version, state);
    }
  }
  return { start, end: current.version, operations, checkpoints };
}

/** The map as it was at a version of the timeline. */
export function stateAt(timeline: Timeline, version: number): MapState {
  const wanted = Math.min(timeline.end, Math.max(timeline.start, Math.round(version)));
  let from = wanted;
  while (!timeline.checkpoints.has(from)) {
    from--;
  }
  let state = timeline.checkpoints.get(from);
  if (!state) {
    throw new Error('A timeline always has its start.');
  }
  for (let next = from + 1; next <= wanted; next++) {
    const operation = operationAt(timeline, next);
    if (operation) {
      state = withChanges(state, next, operation.changes);
    }
  }
  return state;
}

/** The operation that made this version. */
export function operationAt(timeline: Timeline, version: number): Operation | undefined {
  return timeline.operations[version - timeline.start - 1];
}

function revert(
  state: MapState,
  version: number,
  after: OperationChanges,
  before: OperationChanges,
): MapState {
  return {
    ...state,
    version,
    nodes: restore(state.nodes, after.nodes, before.nodes),
    links: restore(state.links, after.edges, before.edges),
    proposedChanges: restore(state.proposedChanges, after.proposedChanges, before.proposedChanges),
    phase: after.phase === null ? state.phase : (before.phase ?? state.phase),
    outcome: after.outcome === null ? state.outcome : (before.outcome ?? state.outcome),
  };
}

/** An item that was there before gets its old value back; one that the operation added goes. */
function restore<T extends { readonly id: string }>(
  items: Readonly<Record<string, T>>,
  after: readonly T[],
  before: readonly T[],
): Readonly<Record<string, T>> {
  if (after.length === 0) {
    return items;
  }
  const old = new Map(before.map((item) => [item.id, item]));
  const result = { ...items };
  for (const item of after) {
    const previous = old.get(item.id);
    if (previous) {
      result[item.id] = previous;
    } else {
      // eslint-disable-next-line @typescript-eslint/no-dynamic-delete -- a copy of our own
      delete result[item.id];
    }
  }
  return result;
}
