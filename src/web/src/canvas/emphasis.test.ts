import { describe, expect, it } from 'vitest';
import { ghost, link, mapWith, node } from '../test/mapFixture';
import { branchColor, branchNumbers, branchPalette, connectedTo } from './emphasis';

const state = mapWith(
  [
    node('a', 'root'),
    node('a1', 'a'),
    node('b', 'root', { order: 1 }),
    ghost('b1', 'b'),
    node('c', 'root', { order: 2 }),
    node('c1', 'c'),
  ],
  { edges: [link('l', 'a1', 'c1')] },
);

describe('branchNumbers', () => {
  it('gives everything in a main branch the number of that branch', () => {
    const numbers = branchNumbers(state);
    expect(numbers.get('a1')).toBe(0);
    expect(numbers.get('b1')).toBe(1);
    expect(numbers.get('c')).toBe(2);
    expect(numbers.has('root')).toBe(false);
  });

  it('uses the palette again after the last colour', () => {
    expect(branchColor(branchPalette.length)).toBe(branchPalette[0]);
    expect(branchColor(undefined)).toBeNull();
  });
});

describe('connectedTo', () => {
  it('is the way up, everything below and the linked nodes', () => {
    expect([...connectedTo(state, 'a')].sort()).toEqual(['a', 'a1', 'root']);
    expect([...connectedTo(state, 'a1')].sort()).toEqual(['a', 'a1', 'c1', 'root']);
  });
});
