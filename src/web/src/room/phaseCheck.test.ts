import { describe, expect, it } from 'vitest';
import { ghost, link, mapWith, node, proposal } from '../test/mapFixture';
import { checkPhase, nextPhase } from './phaseCheck';

const done = (...args: Parameters<typeof checkPhase>) =>
  checkPhase(...args).map((check) => check.isDone);

describe('checkPhase', () => {
  it('counts what people still have to decide, but not the advice about the phase', () => {
    const map = mapWith([node('a', 'root'), ghost('b', 'root')], {
      edges: [link('l', 'a', 'root', { status: 'Proposed' })],
      proposedChanges: [
        proposal('p', { kind: 'SetPriority', nodeId: 'a', priority: 'High' }),
        proposal('q', { kind: 'SetPhase', phase: 'Diverge' }),
      ],
    });

    expect(checkPhase(map, 2)).toEqual([
      { text: 'At least three main branches (now 1)', isDone: false },
      { text: '2 questions still open', isDone: false },
      { text: '3 suggestions still to review', isDone: false },
    ]);
  });

  it('has its own check for every phase', () => {
    const branches = [node('a', 'root'), node('b', 'root'), node('c', 'root')];
    const evidence = node('e', 'a', {
      type: 'Evidence',
      sources: [
        { kind: 'Web', documentId: '', title: 'Page', location: null, snippet: null, url: null },
      ],
    });

    expect(done(mapWith(branches), 0)).toEqual([true, true, true]);
    expect(checkPhase(mapWith([...branches, evidence], { phase: 'Diverge' }), 0)[0]).toEqual({
      text: 'Ideas under every main branch. Still empty: b, c',
      isDone: false,
    });
    expect(done(mapWith(branches, { phase: 'Ground' }), 0)[0]).toBe(false);
    expect(done(mapWith([...branches, evidence], { phase: 'Ground' }), 0)[0]).toBe(true);
    expect(
      done(mapWith([ghost('r', 'root', { type: 'Risk' })], { phase: 'Challenge' }), 0),
    ).toEqual([false, true, false]);
    expect(done(mapWith([node('r', 'root', { type: 'Risk' })], { phase: 'Challenge' }), 0)[0]).toBe(
      true,
    );
    expect(
      done(mapWith([node('a', 'root', { priority: 'Low' })], { phase: 'Converge' }), 0)[0],
    ).toBe(true);
    expect(done(mapWith([], { phase: 'Shape' }), 0)).toEqual([false, false, true, true]);
  });

  it('knows the next phase', () => {
    expect(nextPhase('Seed')).toBe('Diverge');
    expect(nextPhase('Shape')).toBeNull();
  });
});
