import { describe, expect, it } from 'vitest';
import { mapWith, node } from '../test/mapFixture';
import { divide, layoutTree, type LayoutNode, type Placed } from './layout';
import { estimateSize, layoutMap } from './layoutMap';
import { mapLayouts } from './types';

function box(
  id: string,
  children: LayoutNode[] = [],
  change: Partial<LayoutNode> = {},
): LayoutNode {
  return { id, children, width: 100, height: 40, manualPosition: null, ...change };
}

/** Repeatable "random" trees with nodes of different sizes. */
function randomTree(seed: number): LayoutNode {
  let state = seed;
  const next = () => {
    state = (state * 1103515245 + 12345) % 2147483648;
    return state / 2147483648;
  };
  let count = 0;
  const grow = (depth: number): LayoutNode => {
    count += 1;
    const id = `n${String(count)}`;
    const size = { width: 60 + next() * 190, height: 30 + next() * 80 };
    const children = depth === 0 ? 0 : Math.floor(next() * 5);
    return box(
      id,
      Array.from({ length: children }, () => grow(depth - 1)),
      size,
    );
  };
  return box(
    'root',
    Array.from({ length: 7 }, () => grow(3)),
    { width: 280, height: 60 },
  );
}

function overlaps(a: Placed, b: Placed): boolean {
  return (
    Math.abs(a.x - b.x) < (a.width + b.width) / 2 && Math.abs(a.y - b.y) < (a.height + b.height) / 2
  );
}

const at = (layout: ReadonlyMap<string, Placed>, id: string): Placed => {
  const placed = layout.get(id);
  if (!placed) {
    throw new Error(`${id} has no place.`);
  }
  return placed;
};

describe('layout', () => {
  it('puts every branch to the right, or below, or around the centre', () => {
    const root = box(
      'root',
      ['a', 'b', 'c', 'd'].map((id) => box(id, [box(`${id}1`)])),
    );

    const right = layoutTree(root, 'Right');
    expect([...right.values()].filter((place) => place.x <= 0).map((place) => place.id)).toEqual([
      'root',
    ]);
    expect(at(right, 'a1').handle).toBe('right');

    const down = layoutTree(root, 'Down');
    expect([...down.values()].filter((place) => place.y <= 0).map((place) => place.id)).toEqual([
      'root',
    ]);
    expect(at(down, 'a1')).toMatchObject({ side: 'down', handle: 'bottom' });
    expect(at(down, 'a1').y).toBeGreaterThan(at(down, 'a').y);
    expect(at(down, 'a').x).toBeLessThan(at(down, 'b').x);

    const radial = layoutTree(root, 'Radial');
    const distance = (id: string) => Math.hypot(at(radial, id).x, at(radial, id).y);
    // The first branch starts at the top and the others follow clockwise, each on its own ring.
    expect(at(radial, 'a').y).toBeLessThan(0);
    expect(at(radial, 'a').handle).toBe('top');
    expect(distance('a')).toBeCloseTo(distance('c'));
    expect(distance('a1')).toBeGreaterThan(distance('a'));
  });

  it('keeps manual positions in every layout, and the branch below moves along', () => {
    const moved = { x: 900, y: 900 };
    for (const kind of mapLayouts) {
      const plain = layoutTree(box('root', [box('a', [box('b')])]), kind);
      const layout = layoutTree(
        box('root', [box('a', [box('b')], { manualPosition: moved })]),
        kind,
      );
      expect(at(layout, 'a')).toMatchObject(moved);
      expect(at(layout, 'b').x - at(layout, 'a').x).toBeCloseTo(
        at(plain, 'b').x - at(plain, 'a').x,
      );
    }
  });

  it('puts the central topic in the middle and gives the same result every time', () => {
    const layout = layoutTree(randomTree(1));

    expect(at(layout, 'root')).toMatchObject({ x: 0, y: 0 });
    expect([...layoutTree(randomTree(1))]).toEqual([...layout]);
  });

  it.each(
    mapLayouts.flatMap((kind) =>
      Array.from({ length: 40 }, (_, seed) => [kind, seed + 1] as const),
    ),
  )('never puts nodes on top of each other (%s, tree %i)', (kind, seed) => {
    const placed = [...layoutTree(randomTree(seed), kind).values()];

    const collisions = placed.flatMap((a, i) =>
      placed.slice(i + 1).flatMap((b) => (overlaps(a, b) ? [`${a.id} and ${b.id}`] : [])),
    );

    expect(collisions).toEqual([]);
  });

  it('divides equal branches over both sides, clockwise', () => {
    const layout = layoutTree(
      box(
        'root',
        ['a', 'b', 'c', 'd'].map((id) => box(id)),
      ),
    );

    const placed = ['a', 'b', 'c', 'd'].map((id) => at(layout, id));
    expect(placed.map((item) => item.side)).toEqual(['right', 'right', 'left', 'left']);
    const [a, b, c, d] = placed.map((item) => item.y);
    expect(a).toBeLessThan(b ?? 0);
    expect(c).toBeGreaterThan(d ?? 0);
    expect(at(layout, 'a').x).toBe(-at(layout, 'd').x);
  });

  it('balances on the size of branches, not on their number', () => {
    const large = box(
      'large',
      Array.from({ length: 6 }, (_, i) => box(`l${String(i)}`)),
    );

    const { right, left } = divide([large, box('b'), box('c'), box('d')]);

    expect(right.map((item) => item.id)).toEqual(['large']);
    expect(left.map((item) => item.id)).toEqual(['d', 'c', 'b']);
  });

  it('keeps a position set by hand and moves the branch along', () => {
    const child = box('child');
    const automatic = layoutTree(box('root', [box('a', [child])]));
    const moved = layoutTree(
      box('root', [box('a', [child], { manualPosition: { x: 500, y: 300 } })]),
    );

    expect(at(moved, 'a')).toMatchObject({ x: 500, y: 300, side: 'right' });
    expect(at(moved, 'child').x - 500).toBe(at(automatic, 'child').x - at(automatic, 'a').x);
    expect(at(moved, 'child').y).toBe(300);
  });

  it('lets a branch grow the other way when it is dragged to the other side', () => {
    const layout = layoutTree(
      box('root', [box('a', [box('child')], { manualPosition: { x: -400, y: 0 } })]),
    );

    expect(at(layout, 'a').side).toBe('left');
    expect(at(layout, 'child').side).toBe('left');
    expect(at(layout, 'child').x).toBeLessThan(-400);
  });
});

describe('layout of a map', () => {
  const state = mapWith([
    node('a', 'root', { manualPosition: { x: 900, y: 900 } }),
    node('a1', 'a'),
    node('b', 'root', { order: 1 }),
  ]);
  const options = { sizes: new Map(), collapsed: new Set<string>(), focusId: null };

  it('leaves out what is below a collapsed node', () => {
    const layout = layoutMap(state, { ...options, collapsed: new Set(['a']) });

    expect([...layout.keys()].sort()).toEqual(['a', 'b', 'root']);
  });

  it('shows only one branch in focus, in the middle', () => {
    const layout = layoutMap(state, { ...options, collapsed: new Set(['a']), focusId: 'a' });

    expect([...layout.keys()]).toEqual(['a', 'a1']);
    expect(at(layout, 'a')).toMatchObject({ x: 0, y: 0 });
  });

  it('goes back to the whole map when the branch in focus is gone', () => {
    expect(layoutMap(state, { ...options, focusId: 'deleted' }).size).toBe(4);
  });

  it('uses the measured size of a node', () => {
    const size = { width: 321, height: 123 };

    const layout = layoutMap(state, { ...options, sizes: new Map([['b', size]]) });

    expect(at(layout, 'b')).toMatchObject(size);
  });

  it('estimates a higher node for a longer text', () => {
    const short = estimateSize({ label: 'Short', status: 'Accepted' }, false);
    const long = estimateSize({ label: 'A long text. '.repeat(8), status: 'Accepted' }, false);

    expect(long.height).toBeGreaterThan(short.height);
    expect(long.width).toBeGreaterThan(short.width);
  });
});
