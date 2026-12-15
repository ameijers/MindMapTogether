import { layoutTree, type LayoutNode, type Placed, type Size } from './layout';
import { findNode, type MapState } from './state';
import { childrenInGroups, groupOf } from './structure';
import type { MapLayout, MapNode } from './types';

export interface MapLayoutOptions {
  /** Sizes measured on the screen; until then an estimate is used. */
  readonly sizes: ReadonlyMap<string, Size>;
  readonly collapsed: ReadonlySet<string>;
  /** Show only this branch. */
  readonly focusId: string | null;
  readonly layout?: MapLayout;
}

export function layoutMap(
  state: MapState,
  { sizes, collapsed, focusId, layout = 'Balanced' }: MapLayoutOptions,
): ReadonlyMap<string, Placed> {
  const focused = focusId === null ? undefined : findNode(state, focusId);
  const root = focused ?? findNode(state, state.rootNodeId);
  if (!root) {
    return new Map();
  }

  const toLayoutNode = (node: MapNode): LayoutNode => {
    const group = node.id === root.id ? undefined : groupOf(state, node);
    return {
      id: node.id,
      ...(sizes.get(node.id) ?? estimateSize(node, node.id === state.rootNodeId)),
      // One branch on its own is a temporary view; positions on the whole map mean nothing there.
      manualPosition: focused ? null : node.manualPosition,
      frame: group?.id ?? '',
      children:
        collapsed.has(node.id) && node.id !== root.id
          ? []
          : childrenInGroups(state, node.id).map(toLayoutNode),
    };
  };
  return layoutTree(toLayoutNode(root), layout);
}

export const nodeWidth = { min: 96, max: 248, root: 300 } as const;

/** Close enough to place a node before the browser has measured it. */
export function estimateSize(node: Pick<MapNode, 'label' | 'status'>, isRoot: boolean): Size {
  const characterWidth = isRoot ? 10 : 7.2;
  const lineHeight = isRoot ? 28 : 20;
  const padding = isRoot ? 48 : 62;
  const maxWidth = isRoot ? nodeWidth.root : nodeWidth.max;
  const textWidth = node.label.length * characterWidth;
  const width = Math.min(maxWidth, Math.max(nodeWidth.min, textWidth + padding));
  const lines = Math.min(4, Math.max(1, Math.ceil(textWidth / (width - padding))));
  const buttons = node.status === 'Proposed' ? 28 : 0;
  return { width, height: lines * lineHeight + (isRoot ? 24 : 18) + buttons };
}
