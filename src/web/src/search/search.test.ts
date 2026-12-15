import { describe, expect, it } from 'vitest';
import { ghost, mapWith, node } from '../test/mapFixture';
import { findMatches, stepIndex } from './search';

const state = mapWith([
  node('b', 'root', { label: 'Pricing', order: 1 }),
  node('a', 'root', { label: 'Market', order: 0 }),
  node('a1', 'a', { label: 'Small cafés', body: 'Price matters here' }),
  node('a2', 'a', { label: 'Offices', tags: ['pricing'], order: 1 }),
  ghost('g', 'b', { label: 'Pricing per seat' }),
  node('gone', 'b', { label: 'Pricing tiers', isDeleted: true }),
]);

describe('findMatches', () => {
  it('looks in labels, explanations and tags, in the order of the outline', () => {
    expect(findMatches(state, 'pric')).toEqual(['a1', 'a2', 'b', 'g']);
  });

  it('ignores case and accents', () => {
    expect(findMatches(state, 'CAFE')).toEqual(['a1']);
  });

  it('needs every word', () => {
    expect(findMatches(state, 'pricing seat')).toEqual(['g']);
  });

  it('finds nothing for an empty query', () => {
    expect(findMatches(state, '  ')).toEqual([]);
  });
});

describe('stepIndex', () => {
  it('goes round at both ends', () => {
    expect(stepIndex(2, 3, 1)).toBe(0);
    expect(stepIndex(0, 3, -1)).toBe(2);
    expect(stepIndex(0, 0, 1)).toBe(0);
  });
});
