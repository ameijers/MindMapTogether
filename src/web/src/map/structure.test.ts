import { describe, expect, it } from 'vitest';
import { progressOf } from '../tasks/tasks';
import { alice, ghost, mapWith, node } from '../test/mapFixture';
import { predict } from './rules';
import { childrenOf, findNode, type MapState } from './state';
import { allAncestorsOf, canAddParent, childrenInGroups, groupOf } from './structure';
import type { OperationPayload } from './types';

const run = (state: MapState, payload: OperationPayload) => predict(state, payload, alice);
const group = (nodeIds: readonly string[], groupId = 'g'): OperationPayload => ({
  kind: 'SetGroup',
  parentId: 'a',
  groupId,
  label: ' Group ',
  color: 'Teal',
  nodeIds,
});

// a has b, c and d below it; e is next to a.
const tree = () =>
  mapWith([
    node('a', 'root', { order: 0 }),
    node('b', 'a', { order: 0 }),
    node('c', 'a', { order: 1 }),
    node('d', 'a', { order: 2 }),
    node('e', 'root', { order: 1 }),
  ]);

describe('groups, as the server makes them', () => {
  it('frames children of one node, and a node is in one group at a time', () => {
    const first = run(tree(), group(['b', 'd']));
    expect(first.nodes.a?.groups).toEqual([
      { id: 'g', label: 'Group', color: 'Teal', nodeIds: ['b', 'd'] },
    ]);

    const second = run(first, group(['d', 'c'], 'h'));
    expect(second.nodes.a?.groups?.map((item) => [item.id, item.nodeIds])).toEqual([
      ['g', ['b']],
      ['h', ['d', 'c']],
    ]);
  });

  it('refuses nodes that are not next to each other, ghosts and an empty name', () => {
    const state = mapWith([...Object.values(tree().nodes), ghost('x', 'a')]);

    expect(run(state, group(['b', 'e']))).toBe(state);
    expect(run(state, group(['x']))).toBe(state);
    expect(run(state, { ...group(['b']), label: ' ' } as OperationPayload)).toBe(state);
  });

  it('loses members that move away, and goes when it is empty', () => {
    const state = run(tree(), group(['b', 'c']));

    const moved = run(state, { kind: 'MoveNode', nodeId: 'b', newParentId: 'e' });
    expect(moved.nodes.a?.groups?.[0]?.nodeIds).toEqual(['c']);

    const gone = run(moved, { kind: 'DeleteNode', nodeId: 'c' });
    expect(gone.nodes.a?.groups).toBeNull();
  });

  it('can be removed, and the nodes stay', () => {
    const state = run(tree(), group(['b']));

    const result = run(state, { kind: 'DeleteGroup', parentId: 'a', groupId: 'g' });

    expect(result.nodes.a?.groups).toBeNull();
    expect(childrenOf(result, 'a')).toHaveLength(3);
  });

  it('keeps its members next to each other, at the place of the first one', () => {
    const state = run(tree(), group(['b', 'd']));

    expect(childrenInGroups(state, 'a').map((item) => item.id)).toEqual(['b', 'd', 'c']);
    const d = findNode(state, 'd');
    expect(d && groupOf(state, d)?.id).toBe('g');
  });
});

describe('extra parents, as the server keeps them', () => {
  it('puts a node under another node too, and takes it away again', () => {
    const state = run(tree(), { kind: 'AddParent', nodeId: 'b', parentId: 'e' });
    expect(state.nodes.b?.extraParentIds).toEqual(['e']);

    const removed = run(state, { kind: 'RemoveParent', nodeId: 'b', parentId: 'e' });
    expect(removed.nodes.b?.extraParentIds).toBeNull();
  });

  it('never makes a loop, through any parent', () => {
    const state = run(tree(), { kind: 'AddParent', nodeId: 'e', parentId: 'b' });

    expect(canAddParent(state, 'a', 'e')).toBe(false);
    expect(canAddParent(state, 'b', 'a')).toBe(false);
    expect(canAddParent(state, 'root', 'a')).toBe(false);
    expect(canAddParent(state, 'c', 'e')).toBe(true);
    expect(run(state, { kind: 'AddParent', nodeId: 'a', parentId: 'e' })).toBe(state);
    expect(run(state, { kind: 'MoveNode', nodeId: 'a', newParentId: 'e' })).toBe(state);
  });

  it('moves a node to its other parent when its own parent goes, with its branch', () => {
    const state = run(mapWith([...Object.values(tree().nodes), node('f', 'b')]), {
      kind: 'AddParent',
      nodeId: 'b',
      parentId: 'e',
    });

    const result = run(state, { kind: 'DeleteNode', nodeId: 'a' });

    expect(findNode(result, 'a')).toBeUndefined();
    expect(findNode(result, 'c')).toBeUndefined();
    expect(findNode(result, 'b')).toMatchObject({ parentId: 'e', extraParentIds: null });
    expect(findNode(result, 'f')).toMatchObject({ parentId: 'b' });
  });

  it('makes an extra parent the only one when the node moves there', () => {
    const state = run(tree(), { kind: 'AddParent', nodeId: 'b', parentId: 'e' });

    const moved = run(state, { kind: 'MoveNode', nodeId: 'b', newParentId: 'e' });

    expect(moved.nodes.b).toMatchObject({ parentId: 'e', extraParentIds: null });
  });

  it('counts a task once for a node above both of its parents', () => {
    const state = run(
      mapWith([
        ...Object.values(tree().nodes),
        node('t', 'b', { type: 'Action', task: { done: true, owner: null, dueDate: null } }),
      ]),
      { kind: 'AddParent', nodeId: 't', parentId: 'c' },
    );

    const progress = progressOf(state);

    expect(progress.get('b')).toEqual({ done: 1, total: 1 });
    expect(progress.get('c')).toEqual({ done: 1, total: 1 });
    expect(progress.get('a')).toEqual({ done: 1, total: 1 });
    const t = findNode(state, 't');
    expect(t && allAncestorsOf(state, t).map((item) => item.id)).toEqual(['b', 'c', 'a', 'root']);
  });
});
