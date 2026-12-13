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
    );
  }

  const isRoot = from.parentId === null;
  return isRoot || from.side === direction
    ? closest(
        all.filter((item) => item.parentId === from.id && item.side === direction),
        from,
      )
    : from.parentId;
}

function closest(items: readonly Placed[], from: Placed): string | null {
  return (
    items.reduce<Placed | null>(
      (best, item) =>
        !best || Math.abs(item.y - from.y) < Math.abs(best.y - from.y) ? item : best,
      null,
    )?.id ?? null
  );
}
