import { describe, expect, it } from 'vitest';
import { predict } from '../map/rules';
import { type MapState } from '../map/state';
import type { Operation, OperationChanges, OperationPayload } from '../map/types';
import { alice, mapWith, node } from '../test/mapFixture';
import { buildTimeline, operationAt, stateAt } from './timeline';

function changesBetween(before: MapState, after: MapState): [OperationChanges, OperationChanges] {
  const changed = <T>(old: Readonly<Record<string, T>>, now: Readonly<Record<string, T>>) =>
    Object.entries(now).filter(([id, item]) => old[id] !== item);
  const pair = <T>(old: Readonly<Record<string, T>>, now: Readonly<Record<string, T>>) => {
    const items = changed(old, now);
    return [
      items.map(([, item]) => item),
      items.flatMap(([id]) => (old[id] ? [old[id]] : [])),
    ] as const;
  };
  const nodes = pair(before.nodes, after.nodes);
  const edges = pair(before.links, after.links);
  const proposals = pair(before.proposedChanges, after.proposedChanges);
  const phase = before.phase === after.phase;
  const outcome = before.outcome === after.outcome;
  return [
    {
      nodes: nodes[0],
      edges: edges[0],
      proposedChanges: proposals[0],
      phase: phase ? null : after.phase,
      outcome: outcome ? null : after.outcome,
    },
    {
      nodes: nodes[1],
      edges: edges[1],
      proposedChanges: proposals[1],
      phase: phase ? null : before.phase,
      outcome: outcome ? null : before.outcome,
    },
  ];
}

/** What a person sees, without the order of the keys. */
function visible(state: MapState) {
  const active = <T extends { id: string; isDeleted: boolean; status: string }>(
    items: Readonly<Record<string, T>>,
  ) =>
    Object.values(items)
      .filter((item) => !item.isDeleted && item.status !== 'Rejected')
      .sort((a, b) => a.id.localeCompare(b.id));
  return { phase: state.phase, nodes: active(state.nodes), links: active(state.links) };
}

/** A map that went through some changes, with its log, as the server would have it. */
function session(start: MapState) {
  const payloads: OperationPayload[] = [
    { kind: 'AddNode', nodeId: 'a', parentId: 'root', label: 'Food' },
    { kind: 'AddNode', nodeId: 'b', parentId: 'root', label: 'Place' },
    { kind: 'UpdateNode', nodeId: 'a', label: 'Food and drink' },
    {
      kind: 'AddNodes',
      parentId: 'b',
      nodes: [
        { nodeId: 'b1', parentId: null, label: 'Bridge' },
        { nodeId: 'b2', parentId: 'b1', label: 'Kiosk', nodeType: 'Action' },
      ],
    },
    { kind: 'SetTask', nodeId: 'b2', task: { done: true, owner: 'Sam', dueDate: null } },
    { kind: 'AddEdge', edgeId: 'e', fromId: 'a', toId: 'b1', relation: 'Supports' },
    { kind: 'SetPhase', phase: 'Diverge' },
    { kind: 'DeleteNode', nodeId: 'a' },
    { kind: 'MoveNode', nodeId: 'b2', newParentId: 'b' },
  ];
  const states = [start];
  const log: Operation[] = [];
  let state = start;
  for (const payload of payloads) {
    const next = predict(state, payload, alice);
    expect(next, payload.kind).not.toBe(state);
    const [changes, before] = changesBetween(state, next);
    const seq = state.version + 1;
    state = { ...next, version: seq };
    states.push(state);
    log.push({
      id: `op-${String(seq)}`,
      mapId: 'map',
      seq,
      type: payload.kind,
      actor: alice,
      payload,
      status: 'Accepted',
      runId: null,
      clientOpId: null,
      timestamp: '2026-12-15T10:00:00Z',
      changes,
      before,
    });
  }
  // The server leaves out what was removed.
  const current = {
    ...state,
    nodes: Object.fromEntries(Object.entries(state.nodes).filter(([, item]) => !item.isDeleted)),
    links: Object.fromEntries(Object.entries(state.links).filter(([, item]) => !item.isDeleted)),
  };
  return { states, log, current };
}

function must<T>(value: T | null): T {
  if (value === null) {
    throw new Error('Expected a timeline.');
  }
  return value;
}

describe('history playback', () => {
  it('walks back to the start and forward again to every version in between', () => {
    const start = { ...mapWith([node('x', 'root', { label: 'Imported' })]), version: 3 };
    const { states, log, current } = session(start);

    const timeline = must(buildTimeline(current, log));

    expect(timeline).toMatchObject({ start: 3, end: 3 + log.length });
    states.forEach((state) => {
      expect(visible(stateAt(timeline, state.version))).toEqual(visible(state));
    });
    expect(visible(stateAt(timeline, timeline.end))).toEqual(visible(current));
    expect(operationAt(timeline, 4)?.payload.kind).toBe('AddNode');
  });

  it('keeps versions outside the timeline to its start and end', () => {
    const { log, current } = session(mapWith([]));
    const timeline = must(buildTimeline(current, log));

    expect(stateAt(timeline, -5).version).toBe(0);
    expect(stateAt(timeline, 999).version).toBe(timeline.end);
  });

  it('cannot play back a log without what came before, or with gaps', () => {
    const { log, current } = session(mapWith([]));

    expect(
      buildTimeline(
        current,
        log.map((operation) => ({ ...operation, before: null })),
      ),
    ).toBeNull();
    expect(buildTimeline(current, log.slice(0, 3).concat(log.slice(4)))).toBeNull();
  });
});
