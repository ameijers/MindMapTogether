import { suggestionClass } from '../export/mapImage';
import { oppositeOf, type Placed } from '../map/layout';
import { activeLinks, type MapState } from '../map/state';
import type { Position as Point } from '../map/types';
import type { BranchEdgeType, LinkEdgeType } from './edges';
import type { NodeData } from './nodeData';

type Layout = ReadonlyMap<string, Placed>;

/** While somebody drags a node, everything below it comes along. */
export function withDragged(
  layout: Layout,
  dragged: { readonly nodeId: string; readonly position: Point } | null,
): Layout {
  const start = dragged && layout.get(dragged.nodeId);
  if (!start) {
    return layout;
  }
  const dx = dragged.position.x - start.x;
  const dy = dragged.position.y - start.y;
  const branch = new Set([start.id]);
  // Parents come before their children.
  return new Map(
    [...layout].map(([id, place]) => {
      if (place.parentId !== null && branch.has(place.parentId)) {
        branch.add(id);
      }
      return [id, branch.has(id) ? { ...place, x: place.x + dx, y: place.y + dy } : place];
    }),
  );
}

export function nodeAt(layout: Layout, { x, y }: Point, exceptId: string): string | null {
  for (const place of layout.values()) {
    if (
      place.id !== exceptId &&
      Math.abs(place.x - x) <= place.width / 2 &&
      Math.abs(place.y - y) <= place.height / 2
    ) {
      return place.id;
    }
  }
  return null;
}

export interface Bounds {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

export function boundsOf(layout: Layout): Bounds {
  const places = [...layout.values()];
  const left = Math.min(...places.map((place) => place.x - place.width / 2));
  const top = Math.min(...places.map((place) => place.y - place.height / 2));
  const right = Math.max(...places.map((place) => place.x + place.width / 2));
  const bottom = Math.max(...places.map((place) => place.y + place.height / 2));
  return { x: left, y: top, width: right - left, height: bottom - top };
}

/** The lines between the nodes that can be seen. */
export function edgesOf(
  state: MapState,
  layout: Layout,
  data: ReadonlyMap<string, NodeData>,
  selectedId: string | null = null,
): (BranchEdgeType | LinkEdgeType)[] {
  const isDimmed = (id: string) => data.get(id)?.isDimmed ?? false;
  const isFaded = (id: string) => data.get(id)?.isFaded ?? false;
  const edges: (BranchEdgeType | LinkEdgeType)[] = [];

  for (const place of layout.values()) {
    const parent = place.parentId === null ? undefined : layout.get(place.parentId);
    const item = data.get(place.id);
    const node = item?.node;
    if (parent && node) {
      edges.push({
        id: `branch-${place.id}`,
        type: 'branch',
        source: parent.id,
        target: place.id,
        sourceHandle: place.handle,
        targetHandle: oppositeOf(place.handle),
        ...(node.status === 'Proposed' && { className: suggestionClass }),
        data: {
          suggestedBy: node.status === 'Proposed' ? node.createdBy : null,
          isMain: parent.id === state.rootNodeId,
          isDimmed: isDimmed(place.id),
          isFaded: isFaded(place.id),
          color: item.branchColor,
        },
      });
    }
  }

  for (const link of activeLinks(state)) {
    const from = layout.get(link.fromId);
    const to = layout.get(link.toId);
    if (from && to) {
      // Nodes above each other are linked on their outside, with a curve around them.
      const isStacked = Math.abs(from.x - to.x) < (from.width + to.width) / 2;
      const isLeft = to.x < from.x;
      const outside = from.side === 'left' ? 'left' : 'right';
      const start = isStacked ? outside : isLeft ? 'left' : 'right';
      edges.push({
        id: link.id,
        type: 'link',
        source: from.id,
        target: to.id,
        sourceHandle: start,
        targetHandle: isStacked ? start : isLeft ? 'right' : 'left',
        ...(link.status === 'Proposed' && { className: suggestionClass }),
        data: {
          link,
          isStacked,
          isDimmed: isDimmed(from.id) || isDimmed(to.id),
          isFaded: isFaded(from.id) || isFaded(to.id),
          isEmphasized:
            selectedId !== null && (link.fromId === selectedId || link.toId === selectedId),
        },
      });
    }
  }
  return edges;
}
