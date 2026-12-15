import type { Placed } from '../map/layout';

export type Direction = 'left' | 'right' | 'up' | 'down';

/** The node that the arrow keys go to, as it looks on the screen. */
export function neighbour(
  layout: ReadonlyMap<string, Placed>,
  fromId: string | null,
  direction: Direction,
): string | null {
  const from = fromId === null ? undefined : layout.get(fromId);
  if (!from) {
    // Nothing is selected, so start in the middle.
    return layout.keys().next().value ?? null;
  }

  const all = [...layout.values()];
  if (from.side === 'down') {
    return downwards(all, from, direction);
  }
  if (direction === 'up' || direction === 'down') {
    const sign = direction === 'down' ? 1 : -1;
    return closest(
      all.filter(
        (item) =>
          item.id !== from.id &&
          item.depth === from.depth &&
          item.side === from.side &&
          sign * (item.y - from.y) > 0,
      ),
      from,
      'y',
    );
  }

  const isRoot = from.parentId === null;
  return isRoot || from.side === direction
    ? closest(
        all.filter((item) => item.parentId === from.id && item.side === direction),
        from,
        'y',
      )
    : from.parentId;
}

/** A map that grows downwards: down to the children, up to the parent, sideways along the row. */
function downwards(all: readonly Placed[], from: Placed, direction: Direction): string | null {
  switch (direction) {
    case 'up':
      return from.parentId;
    case 'down':
      return closest(
        all.filter((item) => item.parentId === from.id),
        from,
        'x',
      );
    default: {
      const sign = direction === 'right' ? 1 : -1;
      return closest(
        all.filter(
          (item) =>
            item.id !== from.id && item.depth === from.depth && sign * (item.x - from.x) > 0,
        ),
        from,
        'x',
      );
    }
  }
}

function closest(items: readonly Placed[], from: Placed, axis: 'x' | 'y'): string | null {
  return (
    items.reduce<Placed | null>(
      (best, item) =>
        !best || Math.abs(item[axis] - from[axis]) < Math.abs(best[axis] - from[axis])
          ? item
          : best,
      null,
    )?.id ?? null
  );
}
