import { childrenOf, findNode, type MapState } from '../map/state';
import type { MapNode } from '../map/types';

/** Lower case and without accents, so that "cafe" also finds "Café". */
export function simplify(text: string): string {
  return text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLocaleLowerCase();
}

function contains(node: MapNode, words: readonly string[]): boolean {
  const text = simplify([node.label, node.body ?? '', ...node.tags].join('\n'));
  return words.every((word) => text.includes(word));
}

/**
 * The nodes whose label, explanation or tags contain every word of the query, in the order of the
 * outline. Suggestions count too.
 */
export function findMatches(state: MapState, query: string): string[] {
  const words = simplify(query).split(/\s+/).filter(Boolean);
  const root = findNode(state, state.rootNodeId);
  if (words.length === 0 || !root) {
    return [];
  }
  const result: string[] = [];
  const visit = (node: MapNode) => {
    if (contains(node, words)) {
      result.push(node.id);
    }
    for (const child of childrenOf(state, node.id)) {
      visit(child);
    }
  };
  visit(root);
  return result;
}

/** The place in a list of matches after a step forward or back, going round at the ends. */
export function stepIndex(index: number, count: number, step: 1 | -1): number {
  return count === 0 ? 0 : (index + step + count) % count;
}
