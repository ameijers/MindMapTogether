import { describe, expect, it } from 'vitest';
import { emptyOutcome } from '../map/outcome';
import { ghost, mapWith, node } from '../test/mapFixture';
import { slidesOf, stepSlide } from './slides';

const nodes = [
  node('a', 'root'),
  node('a1', 'a'),
  node('a1x', 'a1'),
  node('a1xy', 'a1x'),
  node('a2', 'a', { order: 1 }),
  node('b', 'root', { order: 1 }),
  ghost('g', 'b'),
  ghost('h', 'root'),
];

describe('slidesOf', () => {
  it('goes through the branches with something below them, two levels deep', () => {
    expect(slidesOf(mapWith(nodes))).toEqual([
      { kind: 'title' },
      { kind: 'branch', nodeId: 'root', depth: 0 },
      { kind: 'branch', nodeId: 'a', depth: 1 },
      { kind: 'branch', nodeId: 'a1', depth: 2 },
    ]);
  });

  it('ends with the outcome when there is one', () => {
    const outcome = { ...emptyOutcome('map', '2026-01-01T10:00:00Z'), summary: 'Go' };
    expect(slidesOf(mapWith(nodes, { outcome })).at(-1)).toEqual({ kind: 'outcome' });
  });
});

describe('stepSlide', () => {
  it('stays within the presentation', () => {
    expect(stepSlide(0, 4, -1)).toBe(0);
    expect(stepSlide(3, 4, 1)).toBe(3);
    expect(stepSlide(1, 4, 1)).toBe(2);
  });
});
