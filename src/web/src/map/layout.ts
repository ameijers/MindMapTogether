import { hierarchy, tree } from 'd3-hierarchy';
import type { Position } from './types';

export interface Size {
  readonly width: number;
  readonly height: number;
}

export interface LayoutNode extends Size {
  readonly id: string;
  readonly children: readonly LayoutNode[];
  /** Set by hand. Everything below the node moves along. */
  readonly manualPosition: Position | null;
}

export interface Placed extends Size {
  readonly id: string;
  readonly parentId: string | null;
  readonly depth: number;
  /** The centre of the node. */
  readonly x: number;
  readonly y: number;
  /** The side of its parent that the node is on. */
  readonly side: 'left' | 'right';
}

const columnGap = 56;
const siblingGap = 14;
const branchGap = 30;

/**
 * Places a tree around its root, with branches to the right and to the left. The result follows only
 * from the tree itself, so everybody sees the same map: positions set by hand are shared.
 */
export function layoutTree(root: LayoutNode): ReadonlyMap<string, Placed> {
  const result = new Map<string, Placed>();
  result.set(root.id, {
    id: root.id,
    parentId: null,
    depth: 0,
    x: root.manualPosition?.x ?? 0,
    y: root.manualPosition?.y ?? 0,
    width: root.width,
    height: root.height,
    side: 'right',
  });

  const { right, left } = divide(root.children);
  for (const [children, side] of [
    [right, 'right'],
    [left, 'left'],
  ] as const) {
    const offsets = layoutSide({ ...root, children }, side);
    for (const child of children) {
      place(child, root.id, 1, side, false, offsets, result);
    }
  }
  return result;
}

/**
 * Clockwise: the first branches go down the right side, the others up the left side. The line is
 * drawn where both sides are closest in height. A growing branch therefore moves at most its
 * neighbours to the other side, and never shuffles the map.
 */
export function divide(branches: readonly LayoutNode[]): {
  right: readonly LayoutNode[];
  left: readonly LayoutNode[];
} {
  const heights = branches.map(heightOf);
  const total = heights.reduce((sum, height) => sum + height, 0);
  let best = branches.length;
  let smallest = Infinity;
  let onRight = 0;
  heights.forEach((height, index) => {
    onRight += height;
    const difference = Math.abs(total - 2 * onRight);
    // On a tie the right side gets more, because people read from there.
    if (difference <= smallest) {
      smallest = difference;
      best = index + 1;
    }
  });
  return { right: branches.slice(0, best), left: branches.slice(best).reverse() };
}

function heightOf(node: LayoutNode): number {
  const below = node.children.reduce((sum, child) => sum + heightOf(child), 0);
  return Math.max(node.height + siblingGap, below);
}

/** Where each node is, seen from the centre of its parent. */
function layoutSide(root: LayoutNode, side: Placed['side']): ReadonlyMap<string, Position> {
  const layout = tree<LayoutNode>()
    .nodeSize([1, 1])
    .separation(
      (a, b) =>
        (a.data.height + b.data.height) / 2 + (a.parent === b.parent ? siblingGap : branchGap),
    )(hierarchy(root, (node) => node.children));

  // Nodes of the same depth share a column, so that different depths can never overlap.
  const widths: number[] = [];
  layout.each((node) => {
    widths[node.depth] = Math.max(widths[node.depth] ?? 0, node.data.width);
  });
  const starts: number[] = [];
  widths.forEach((_, depth) => {
    starts[depth] =
      depth === 0
        ? -root.width / 2
        : (starts[depth - 1] ?? 0) + (widths[depth - 1] ?? 0) + columnGap;
  });

  const centre = (depth: number, width: number) => (starts[depth] ?? 0) + width / 2;
  const direction = side === 'right' ? 1 : -1;
  const offsets = new Map<string, Position>();
  layout.each((node) => {
    if (node.parent) {
      offsets.set(node.data.id, {
        x:
          direction *
          (centre(node.depth, node.data.width) - centre(node.parent.depth, node.parent.data.width)),
        // d3 draws from top to bottom; here the tree lies on its side.
        y: node.x - node.parent.x,
      });
    }
  });
  return offsets;
}

function place(
  node: LayoutNode,
  parentId: string,
  depth: number,
  parentSide: Placed['side'],
  isMirrored: boolean,
  offsets: ReadonlyMap<string, Position>,
  result: Map<string, Placed>,
): void {
  const parent = result.get(parentId) ?? { x: 0, y: 0 };
  const offset = offsets.get(node.id) ?? { x: 0, y: 0 };
  const automatic = { x: parent.x + (isMirrored ? -offset.x : offset.x), y: parent.y + offset.y };
  const position = node.manualPosition ?? automatic;

  // A branch that was dragged to the other side of its parent grows in that direction.
  const side = node.manualPosition ? (position.x < parent.x ? 'left' : 'right') : parentSide;
  const mirrored = side === parentSide ? isMirrored : !isMirrored;

  result.set(node.id, {
    id: node.id,
    parentId,
    depth,
    ...position,
    width: node.width,
    height: node.height,
    side,
  });
  for (const child of node.children) {
    place(child, node.id, depth + 1, side, mirrored, offsets, result);
  }
}
