import { describe, expect, it } from 'vitest';
import { alice, ghost, link, mapWith, node, proposal } from '../test/mapFixture';
import { predict } from './rules';
import { activeLinks, childrenOf, findNode, openChanges, type MapState } from './state';
import type { OperationPayload } from './types';

const run = (state: MapState, payload: OperationPayload) => predict(state, payload, alice);
const ids = (state: MapState, parentId: string) => childrenOf(state, parentId).map((n) => n.id);

describe('predicting own changes', () => {
  it('adds a node at the end, or before a sibling', () => {
    const state = mapWith([node('a', 'root', { order: 0 }), node('b', 'root', { order: 1024 })]);

    const atEnd = run(state, { kind: 'AddNode', nodeId: 'x', parentId: 'root', label: ' New ' });
    const between = run(state, {
      kind: 'AddNode',
      nodeId: 'x',
      parentId: 'root',
      label: 'New',
      beforeNodeId: 'b',
    });

    expect(ids(atEnd, 'root')).toEqual(['a', 'b', 'x']);
    expect(atEnd.nodes.x).toMatchObject({ label: 'New', type: 'Idea', createdBy: alice });
    expect(ids(between, 'root')).toEqual(['a', 'x', 'b']);
  });

  it('makes room when there is no number left between two siblings', () => {
    const state = mapWith([node('a', 'root', { order: 5 }), node('b', 'root', { order: 6 })]);

    const result = run(state, {
      kind: 'AddNode',
      nodeId: 'x',
      parentId: 'root',
      label: 'x',
      beforeNodeId: 'b',
    });

    expect(ids(result, 'root')).toEqual(['a', 'x', 'b']);
  });

  it('does not build on a ghost', () => {
    const state = mapWith([ghost('g', 'root')]);

    expect(run(state, { kind: 'AddNode', nodeId: 'x', parentId: 'g', label: 'x' })).toBe(state);
  });

  it('changes only the given fields, and an empty body clears it', () => {
    const state = mapWith([node('a', 'root', { label: 'Old', body: 'Text', type: 'Risk' })]);

    expect(
      run(state, { kind: 'UpdateNode', nodeId: 'a', label: 'New', body: null }).nodes.a,
    ).toMatchObject({ label: 'New', body: 'Text', type: 'Risk' });
    expect(run(state, { kind: 'UpdateNode', nodeId: 'a', body: '' }).nodes.a).toMatchObject({
      label: 'Old',
      body: null,
    });
  });

  it('gives a node its look, and an empty look is the standard one', () => {
    const state = mapWith([node('a', 'root')]);
    const style = { color: 'Teal', icon: null, shape: 'Square' } as const;

    const styled = run(state, { kind: 'SetStyle', nodeId: 'a', style });
    const cleared = run(styled, {
      kind: 'SetStyle',
      nodeId: 'a',
      style: { color: null, icon: null, shape: null },
    });

    expect(findNode(styled, 'a')?.style).toEqual(style);
    expect(findNode(cleared, 'a')?.style).toBeNull();
  });

  it('moves a branch, but not into itself', () => {
    const state = mapWith([node('a', 'root'), node('a1', 'a'), node('b', 'root', { order: 1 })]);

    const moved = run(state, { kind: 'MoveNode', nodeId: 'a', newParentId: 'b' });

    expect(ids(moved, 'b')).toEqual(['a']);
    expect(ids(moved, 'a')).toEqual(['a1']);
    expect(run(state, { kind: 'MoveNode', nodeId: 'a', newParentId: 'a1' })).toBe(state);
    expect(run(state, { kind: 'MoveNode', nodeId: 'root', newParentId: 'a' })).toBe(state);
  });

  it('deletes a whole branch with its links and the proposals about it', () => {
    const state = mapWith([node('a', 'root'), node('a1', 'a'), node('b', 'root')], {
      edges: [link('l', 'a1', 'b')],
      proposedChanges: [proposal('p', { kind: 'SetPriority', nodeId: 'a1', priority: 'High' })],
    });

    const result = run(state, { kind: 'DeleteNode', nodeId: 'a' });

    expect(ids(result, 'root')).toEqual(['b']);
    expect(findNode(result, 'a1')).toBeUndefined();
    expect(activeLinks(result)).toEqual([]);
    expect(openChanges(result)).toEqual([]);
    expect(run(state, { kind: 'DeleteNode', nodeId: 'root' })).toBe(state);
  });

  it('links two accepted nodes once', () => {
    const state = mapWith([node('a', 'root'), node('b', 'root'), ghost('g', 'root')]);
    const add = (edgeId: string, toId: string): OperationPayload => ({
      kind: 'AddEdge',
      edgeId,
      fromId: 'a',
      toId,
      relation: 'DependsOn',
    });

    const linked = run(state, add('l', 'b'));

    expect(activeLinks(linked)).toHaveLength(1);
    expect(run(linked, add('l2', 'b'))).toBe(linked);
    expect(run(state, add('l', 'a'))).toBe(state);
    expect(run(state, add('l', 'g'))).toBe(state);
    expect(activeLinks(run(linked, { kind: 'DeleteEdge', edgeId: 'l' }))).toEqual([]);
  });

  it('accepts a ghost together with the ghosts above it', () => {
    const state = mapWith([ghost('g', 'root'), ghost('g1', 'g'), ghost('g2', 'g1')]);

    const result = run(state, { kind: 'AcceptSuggestion', suggestionId: 'g1' });

    expect(['g', 'g1', 'g2'].map((id) => result.nodes[id]?.status)).toEqual([
      'Accepted',
      'Accepted',
      'Proposed',
    ]);
  });

  it('rejects a ghost together with everything below it', () => {
    const state = mapWith([node('a', 'root'), ghost('g', 'root'), ghost('g1', 'g')], {
      edges: [link('l', 'g1', 'a', { status: 'Proposed' })],
    });

    const result = run(state, { kind: 'RejectSuggestion', suggestionId: 'g' });

    expect(ids(result, 'root')).toEqual(['a']);
    expect(activeLinks(result)).toEqual([]);
  });

  it('carries out a proposed change when it is accepted', () => {
    const state = mapWith([node('a', 'root')], {
      proposedChanges: [
        proposal('delete', { kind: 'DeleteNode', nodeId: 'a' }),
        proposal('merge', { kind: 'MergeNodes', nodeIds: ['a', 'root'], label: 'x' }),
      ],
    });

    const result = run(state, { kind: 'AcceptSuggestion', suggestionId: 'delete' });

    expect(findNode(result, 'a')).toBeUndefined();
    expect(result.proposedChanges.delete?.status).toBe('Accepted');
    // Too complex to predict: the server does it.
    expect(run(state, { kind: 'AcceptSuggestion', suggestionId: 'merge' })).toBe(state);
  });

  it('sets position, priority and phase', () => {
    const state = mapWith([node('a', 'root')]);

    expect(
      run(state, { kind: 'SetNodePosition', nodeId: 'a', position: { x: 1, y: 2 } }).nodes.a,
    ).toMatchObject({ manualPosition: { x: 1, y: 2 } });
    expect(
      run(state, { kind: 'SetPriority', nodeId: 'a', priority: 'Low' }).nodes.a?.priority,
    ).toBe('Low');
    expect(run(state, { kind: 'SetPhase', phase: 'Shape' }).phase).toBe('Shape');
  });

  it('accepts the suggested group together with a move into it', () => {
    const state = mapWith([node('a', 'root'), ghost('group', 'root')], {
      proposedChanges: [proposal('move', { kind: 'MoveNode', nodeId: 'a', newParentId: 'group' })],
    });

    const result = run(state, { kind: 'AcceptSuggestion', suggestionId: 'move' });

    expect(ids(result, 'group')).toEqual(['a']);
    expect(findNode(result, 'group')?.status).toBe('Accepted');
    expect(openChanges(run(state, { kind: 'RejectSuggestion', suggestionId: 'group' }))).toEqual(
      [],
    );
  });

  it('closes other suggestions for a phase when somebody chooses one', () => {
    const state = mapWith([node('a', 'root')], {
      proposedChanges: [
        proposal('phase', { kind: 'SetPhase', phase: 'Shape' }),
        proposal('priority', { kind: 'SetPriority', nodeId: 'a', priority: 'High' }),
      ],
    });

    const result = run(state, { kind: 'SetPhase', phase: 'Diverge' });

    expect(openChanges(result).map((change) => change.id)).toEqual(['priority']);
  });

  it('changes one item of the outcome and leaves the rest', () => {
    const first = run(mapWith([]), {
      kind: 'SetOutcomeItem',
      section: 'Decisions',
      itemId: 'd1',
      text: ' Rent it ',
      detail: ' ',
    });
    const second = run(first, {
      kind: 'SetOutcomeItem',
      section: 'Decisions',
      itemId: 'd2',
      text: 'Start in May',
    });

    expect(first.outcome.decisions).toMatchObject([
      { id: 'd1', text: 'Rent it', detail: null, editedBy: alice },
    ]);
    const removed = run(second, { kind: 'RemoveOutcomeItem', section: 'Decisions', itemId: 'd1' });
    expect(removed.outcome.decisions.map((item) => item.id)).toEqual(['d2']);
    expect(run(removed, { kind: 'RemoveOutcomeItem', section: 'Decisions', itemId: 'd1' })).toBe(
      removed,
    );
  });
});
