import { suggestionClass } from '../export/mapImage';
import { oppositeOf, type Placed } from '../map/layout';
import { MarkerType } from '@xyflow/react';
import { activeLinks, findNode, type MapState } from '../map/state';
import { extraParentsOf, groupsOf } from '../map/structure';
import type { MapLayout, Position as Point } from '../map/types';
import type { BranchEdgeType, LinkEdgeType } from './edges';
import type { FrameData } from './GroupFrame';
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

/** Room around the nodes in a frame, with room for its name at the top. */
export const framePadding = { top: 24, side: 10, bottom: 10 } as const;

/** Around each node of a group on a radial map, where its nodes lie on a curve. */
export const nodeFramePadding = 6;

/**
 * A frame of a group, with its centre, around the members that can be seen. Their branches go on
 * outside it: a rectangle around them could cover nodes of other branches. On a radial map the
 * members lie on a curve, so each gets a frame of its own, and the first one carries the name.
 */
export interface Frame extends FrameData {
  readonly id: string;
  readonly x: number;
  readonly y: number;
}

export function framesOf(
  state: MapState,
  layout: Layout,
  data: ReadonlyMap<string, NodeData>,
  kind: MapLayout = 'Balanced',
): Frame[] {
  const frames: Frame[] = [];
  for (const parentId of layout.keys()) {
    const parent = findNode(state, parentId);
    for (const group of parent ? groupsOf(parent) : []) {
      const places = group.nodeIds
        .map((id) => layout.get(id))
        .filter((place): place is Placed => place?.parentId === parentId);
      const first = places[0];
      if (!first) {
        continue;
      }
      const common = {
        groupId: group.id,
        label: group.label,
        color: group.color,
        firstMemberId: first.id,
        isDimmed: places.every((place) => data.get(place.id)?.isDimmed ?? false),
      };
      const parts =
        kind === 'Radial'
          ? places.map((place) => ({ places: [place], padding: nodePadding }))
          : [{ places, padding: framePadding }];
      parts.forEach((part, index) => {
        const left = Math.min(...part.places.map((place) => place.x - place.width / 2));
        const right = Math.max(...part.places.map((place) => place.x + place.width / 2));
        const top = Math.min(...part.places.map((place) => place.y - place.height / 2));
        const bottom = Math.max(...part.places.map((place) => place.y + place.height / 2));
        const box = {
          left: left - part.padding.side,
          right: right + part.padding.side,
          top: top - part.padding.top,
          bottom: bottom + part.padding.bottom,
        };
        frames.push({
          ...common,
          id: index === 0 ? group.id : `${group.id}-${String(index)}`,
          x: (box.left + box.right) / 2,
          y: (box.top + box.bottom) / 2,
          width: box.right - box.left,
          height: box.bottom - box.top,
          showsLabel: index === 0,
          isCompact: kind === 'Radial',
        });
      });
    }
  }
  return frames;
}

const nodePadding = { top: nodeFramePadding, side: nodeFramePadding, bottom: nodeFramePadding };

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

  // A node that is also under another node gets a line from there too, with an arrow at its end.
  for (const node of Object.values(state.nodes)) {
    const place = layout.get(node.id);
    const item = data.get(node.id);
    for (const parentId of place && item ? extraParentsOf(node) : []) {
      const parent = layout.get(parentId);
      if (!place || !parent || !findNode(state, parentId)) {
        continue;
      }
      const isLeft = place.x < parent.x;
      const color = data.get(parentId)?.branchColor ?? null;
      edges.push({
        id: `extra-${parentId}-${node.id}`,
        type: 'branch',
        source: parent.id,
        target: place.id,
        sourceHandle: isLeft ? 'left' : 'right',
        targetHandle: isLeft ? 'right' : 'left',
        markerEnd: {
          type: MarkerType.ArrowClosed,
          width: 14,
          height: 14,
          color: color ?? undefined,
        },
        data: {
          suggestedBy: null,
          isMain: false,
          isDimmed: isDimmed(place.id) || isDimmed(parent.id),
          isFaded: isFaded(place.id) || isFaded(parent.id),
          color,
          isExtra: true,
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
