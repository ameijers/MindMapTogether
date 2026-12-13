import { useEffect, useMemo, useRef, useState } from 'react';
import type { Placed } from '../map/layout';

type Layout = ReadonlyMap<string, Placed>;

const duration = 200;

/** Lets nodes move to their new place instead of jumping there. */
export function useGlide(target: Layout, isInstant: boolean): Layout {
  const [shown, setShown] = useState(target);
  const last = useRef(target);

  useEffect(() => {
    const from = last.current;
    let start: number | null = null;
    let frame = 0;
    const step = (now: number) => {
      start ??= now;
      const progress = isInstant ? 1 : Math.min(1, (now - start) / duration);
      last.current = progress === 1 ? target : between(from, target, 1 - (1 - progress) ** 3);
      setShown(last.current);
      if (progress < 1) {
        frame = requestAnimationFrame(step);
      }
    };
    frame = requestAnimationFrame(step);
    return () => {
      cancelAnimationFrame(frame);
    };
  }, [target, isInstant]);

  // A new node is there at once, so that its text box gets every letter that is typed.
  return useMemo(
    () => (isInstant || shown === target ? target : between(shown, target, 0)),
    [isInstant, shown, target],
  );
}

export function between(from: Layout, to: Layout, progress: number): Layout {
  const result = new Map<string, Placed>();
  for (const place of to.values()) {
    // A new node comes out of its parent.
    const origin =
      from.get(place.id) ?? (place.parentId === null ? undefined : from.get(place.parentId));
    const { x, y } = origin ?? place;
    result.set(place.id, {
      ...place,
      x: x + (place.x - x) * progress,
      y: y + (place.y - y) * progress,
    });
  }
  return result;
}
