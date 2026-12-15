import { tokens } from '@fluentui/react-components';
import { activeLinks, branchOf, childrenOf, findNode, type MapState } from '../map/state';
import { allAncestorsOf, allBelow } from '../map/structure';

/** Colours for the main branches. Palette tokens, so that they also work in dark mode. */
export const branchPalette: readonly string[] = [
  tokens.colorPaletteBlueBorderActive,
  tokens.colorPaletteBerryBorderActive,
  tokens.colorPaletteTealBorderActive,
  tokens.colorPalettePumpkinBorderActive,
  tokens.colorPaletteLavenderBorderActive,
  tokens.colorPaletteForestBorderActive,
  tokens.colorPaletteCranberryBorderActive,
  // Marigold was too light for a line on a light canvas (WCAG AA asks 3:1).
  tokens.colorPaletteBrownBorderActive,
];

/** For every node below the central topic: the number of its main branch, from top to bottom. */
export function branchNumbers(state: MapState): ReadonlyMap<string, number> {
  const result = new Map<string, number>();
  childrenOf(state, state.rootNodeId).forEach((main, index) => {
    for (const item of branchOf(state, main)) {
      result.set(item.id, index);
    }
  });
  return result;
}

export function branchColor(branch: number | undefined): string | null {
  return branch === undefined ? null : (branchPalette[branch % branchPalette.length] ?? null);
}

/**
 * What belongs to a node: every way up to the central topic, everything below it, also under the
 * nodes it is the extra parent of, and the nodes that it is linked with.
 */
export function connectedTo(state: MapState, nodeId: string): ReadonlySet<string> {
  const node = findNode(state, nodeId);
  if (!node) {
    return new Set();
  }
  const result = new Set<string>([
    ...allAncestorsOf(state, node).map((item) => item.id),
    ...allBelow(state, node).map((item) => item.id),
  ]);
  for (const link of activeLinks(state)) {
    if (link.fromId === nodeId) {
      result.add(link.toId);
    } else if (link.toId === nodeId) {
      result.add(link.fromId);
    }
  }
  return result;
}
