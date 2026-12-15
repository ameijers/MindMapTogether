import { hierarchy, tree } from 'd3-hierarchy';
import type { MapLayout, Position } from './types';

export interface Size {
  readonly width: number;
  readonly height: number;
}

export interface LayoutNode extends Size {
  readonly id: string;
  readonly children: readonly LayoutNode[];
  /** Set by hand. Everything below the node moves along. */
  readonly manualPosition: Position | null;
  /**
   * The group that the node is in. Neighbours in different groups, or with and without one, get more
   * space between them, so that a frame never touches another node.
   */
  readonly frame?: string;
}

export interface Placed extends Size {
  readonly id: string;
  readonly parentId: string | null;
  readonly depth: number;
  /** The centre of the node. */
  readonly x: number;
  readonly y: number;
  /** The side of its parent that the node is on; "down" when the map grows downwards. */
  readonly side: 'left' | 'right' | 'down';
  /** Where the line from its parent leaves the parent. It arrives on the other side of the node. */
  readonly handle: Handle;
}

export type Handle = 'left' | 'right' | 'top' | 'bottom';

const columnGap = 56;
const rowGap = 48;
const siblingGap = 14;
const branchGap = 30;
const ringGap = 40;
/** Extra space between a group and what is next to it. */
export const groupGap = 22;

/** More space where a frame of a group ends. */
function frameGap(a: LayoutNode, b: LayoutNode): number {
  return (a.frame ?? '') === (b.frame ?? '') ? 0 : groupGap;
}

/**
 * Places a tree around its root. The result follows only from the tree and the kind of layout, so
 * everybody sees the same map: positions set by hand are shared.
 * - Balanced: branches to the right and to the left.
 * - Right: all branches to the right.
 * - Down: from the top down, like an organisation chart.
 * - Radial: the main branches in a circle around the root, each level on a ring of its own.
 */
export function layoutTree(
  root: LayoutNode,
  kind: MapLayout = 'Balanced',
): ReadonlyMap<string, Placed> {
  const result = new Map<string, Placed>();
  result.set(root.id, {
    id: root.id,
    parentId: null,
    depth: 0,
    x: root.manualPosition?.x ?? 0,
    y: root.manualPosition?.y ?? 0,
    width: root.width,
    height: root.height,
    side: kind === 'Down' ? 'down' : 'right',
    handle: kind === 'Down' ? 'bottom' : 'right',
  });

  if (kind === 'Down' || kind === 'Radial') {
    const offsets = kind === 'Down' ? layoutDown(root) : layoutRadial(root);
    for (const child of root.children) {
      place(child, root.id, 1, kind === 'Down' ? 'down' : 'right', false, offsets, result, kind);
    }
    return result;
  }

  const { right, left } =
    kind === 'Right' ? { right: root.children, left: [] } : divide(root.children);
  for (const [children, side] of [
    [right, 'right'],
    [left, 'left'],
  ] as const) {
    const offsets = layoutSide({ ...root, children }, side);
    for (const child of children) {
      place(child, root.id, 1, side, false, offsets, result, kind);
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
    // A group stays on one side.
    const next = branches[index + 1];
    const splitsGroup =
      next !== undefined &&
      (branches[index]?.frame ?? '') !== '' &&
      branches[index]?.frame === next.frame;
    // On a tie the right side gets more, because people read from there.
    if (!splitsGroup && difference <= smallest) {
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
function layoutSide(root: LayoutNode, side: 'left' | 'right'): ReadonlyMap<string, Position> {
  const layout = tree<LayoutNode>()
    .nodeSize([1, 1])
    .separation(
      (a, b) =>
        (a.data.height + b.data.height) / 2 +
        (a.parent === b.parent ? siblingGap : branchGap) +
        frameGap(a.data, b.data),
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

/** The same tree as layoutSide, turned a quarter: siblings side by side, each level a row lower. */
function layoutDown(root: LayoutNode): ReadonlyMap<string, Position> {
  const layout = tree<LayoutNode>()
    .nodeSize([1, 1])
    .separation(
      (a, b) =>
        (a.data.width + b.data.width) / 2 +
        (a.parent === b.parent ? siblingGap : branchGap) * 2 +
        frameGap(a.data, b.data),
    )(hierarchy(root, (node) => node.children));

  const heights: number[] = [];
  layout.each((node) => {
    heights[node.depth] = Math.max(heights[node.depth] ?? 0, node.data.height);
  });
  const middles: number[] = [];
  heights.forEach((height, depth) => {
    middles[depth] =
      depth === 0
        ? 0
        : (middles[depth - 1] ?? 0) + ((heights[depth - 1] ?? 0) + height) / 2 + rowGap;
  });

  const offsets = new Map<string, Position>();
  layout.each((node) => {
    if (node.parent) {
      offsets.set(node.data.id, {
        x: node.x - node.parent.x,
        y: (middles[node.depth] ?? 0) - (middles[node.parent.depth] ?? 0),
      });
    }
  });
  return offsets;
}

/**
 * Each level on a ring. The order around the circle comes from the same tree as the other layouts;
 * every ring is made just large enough that no two nodes on it, seen as circles around their corners,
 * touch, and rings are further apart than the largest nodes on them.
 */
function layoutRadial(root: LayoutNode): ReadonlyMap<string, Position> {
  const reach = (node: LayoutNode) => Math.hypot(node.width, node.height) / 2;
  const layout = tree<LayoutNode>()
    .nodeSize([1, 1])
    .separation(
      (a, b) =>
        reach(a.data) +
        reach(b.data) +
        (a.parent === b.parent ? 1 : 2) * siblingGap +
        frameGap(a.data, b.data),
    )(hierarchy(root, (node) => node.children));

  const levels: (typeof layout)[][] = [];
  layout.each((node) => {
    (levels[node.depth] ??= []).push(node);
  });
  const xs = layout
    .descendants()
    .filter((node) => node.depth > 0)
    .map((node) => node.x);
  const start = Math.min(...xs);
  const largest = Math.max(...layout.descendants().map((node) => reach(node.data)));
  // The gap where the circle closes is as large as a gap between two branches.
  const span = Math.max(...xs) - start + 2 * largest + branchGap;
  const angleOf = (x: number) => ((x - start) / span) * 2 * Math.PI - Math.PI / 2;

  const radii: number[] = [0];
  for (let depth = 1; depth < levels.length; depth++) {
    const level = levels[depth] ?? [];
    const widest = (items: readonly (typeof layout)[]) =>
      Math.max(0, ...items.map((node) => reach(node.data)));
    let radius =
      (radii[depth - 1] ?? 0) + widest(levels[depth - 1] ?? []) + widest(level) + ringGap;
    level.forEach((a, i) => {
      for (const b of level.slice(i + 1)) {
        const turn = Math.abs(angleOf(a.x) - angleOf(b.x));
        const chord = 2 * Math.sin(Math.min(turn, 2 * Math.PI - turn) / 2);
        const needed = reach(a.data) + reach(b.data) + siblingGap;
        radius = Math.max(radius, chord > 0 ? needed / chord : radius);
      }
    });
    radii[depth] = radius;
  }

  const absolute = new Map<string, Position>();
  layout.each((node) => {
    const radius = radii[node.depth] ?? 0;
    const angle = angleOf(node.x);
    absolute.set(node.data.id, { x: radius * Math.cos(angle), y: radius * Math.sin(angle) });
  });
  const offsets = new Map<string, Position>();
  layout.each((node) => {
    const at = absolute.get(node.data.id);
    const parent = node.parent && absolute.get(node.parent.data.id);
    if (at && parent) {
      offsets.set(node.data.id, { x: at.x - parent.x, y: at.y - parent.y });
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
  kind: MapLayout,
): void {
  const parent = result.get(parentId) ?? { x: 0, y: 0 };
  const offset = offsets.get(node.id) ?? { x: 0, y: 0 };
  const automatic = { x: parent.x + (isMirrored ? -offset.x : offset.x), y: parent.y + offset.y };
  const position = node.manualPosition ?? automatic;
  const side = sideOf(kind, node, position, parent, parentSide);
  // A branch that was dragged to the other side of its parent grows in that direction. The other
  // layouts grow in one direction only, or outwards all around.
  const isHorizontal = kind === 'Balanced' || kind === 'Right';
  const mirrored = !isHorizontal || side === parentSide ? isMirrored : !isMirrored;

  result.set(node.id, {
    id: node.id,
    parentId,
    depth,
    ...position,
    width: node.width,
    height: node.height,
    side,
    handle: handleOf(kind, side, position, parent),
  });
  for (const child of node.children) {
    place(child, node.id, depth + 1, side, mirrored, offsets, result, kind);
  }
}

function sideOf(
  kind: MapLayout,
  node: LayoutNode,
  position: Position,
  parent: Position,
  parentSide: Placed['side'],
): Placed['side'] {
  if (kind === 'Down') {
    return 'down';
  }
  if (kind === 'Radial' || node.manualPosition) {
    return position.x < parent.x ? 'left' : 'right';
  }
  return parentSide;
}

function handleOf(
  kind: MapLayout,
  side: Placed['side'],
  position: Position,
  parent: Position,
): Handle {
  if (side === 'down') {
    return 'bottom';
  }
  if (kind !== 'Radial') {
    return side;
  }
  // Nodes are wider than high, so a line leaves from the top or bottom only when it goes steeply.
  const dx = position.x - parent.x;
  const dy = position.y - parent.y;
  if (Math.abs(dy) > Math.abs(dx) * 1.5) {
    return dy > 0 ? 'bottom' : 'top';
  }
  return dx < 0 ? 'left' : 'right';
}

const opposites: Readonly<Record<Handle, Handle>> = {
  left: 'right',
  right: 'left',
  top: 'bottom',
  bottom: 'top',
};

export function oppositeOf(handle: Handle): Handle {
  return opposites[handle];
}
