import { describe, expect, it } from 'vitest';
import { layoutTree, type LayoutNode } from '../map/layout';
import { neighbour } from './neighbour';

const box = (id: string, children: LayoutNode[] = []): LayoutNode => ({
  id,
  children,
  width: 100,
  height: 40,
  manualPosition: null,
});

describe('arrow keys on a map that grows downwards', () => {
  const layout = layoutTree(
    box('root', [box('a', [box('a1'), box('a2')]), box('b', [box('b1')])]),
    'Down',
  );

  it('goes down to the children and up to the parent', () => {
    expect(neighbour(layout, 'root', 'down')).toMatch(/^[ab]$/);
    expect(neighbour(layout, 'a', 'down')).toMatch(/^a[12]$/);
    expect(neighbour(layout, 'a1', 'up')).toBe('a');
  });

  it('goes sideways along a row', () => {
    expect(neighbour(layout, 'a', 'right')).toBe('b');
    expect(neighbour(layout, 'b', 'left')).toBe('a');
    expect(neighbour(layout, 'a1', 'right')).toBe('a2');
    expect(neighbour(layout, 'a', 'left')).toBeNull();
  });
});
