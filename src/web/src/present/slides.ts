import { acceptedOnly, childrenOf, findNode, type MapState } from '../map/state';

/**
 * One step of a presentation. The map slides show a part of the map; the first and the last slide are
 * about the map as a whole.
 */
export type Slide =
  | { readonly kind: 'title' }
  | { readonly kind: 'branch'; readonly nodeId: string; readonly depth: number }
  | { readonly kind: 'outcome' };

/** How deep the presentation goes: the central topic, the main branches and the level below. */
const maxDepth = 2;

/**
 * The slides of a map: the title, the central topic with its main branches, then every branch with
 * something below it, from top to bottom, and at the end the outcome when there is one. Suggestions
 * are not part of it.
 */
export function slidesOf(state: MapState): Slide[] {
  const accepted = acceptedOnly(state);
  const slides: Slide[] = [{ kind: 'title' }];
  const visit = (nodeId: string, depth: number) => {
    const children = childrenOf(accepted, nodeId);
    if (children.length === 0 && depth > 0) {
      return;
    }
    slides.push({ kind: 'branch', nodeId, depth });
    if (depth < maxDepth) {
      for (const child of children) {
        visit(child.id, depth + 1);
      }
    }
  };
  if (findNode(accepted, state.rootNodeId)) {
    visit(state.rootNodeId, 0);
  }
  if (hasOutcome(state)) {
    slides.push({ kind: 'outcome' });
  }
  return slides;
}

export function hasOutcome({ outcome }: MapState): boolean {
  return (
    outcome.summary.trim() !== '' ||
    outcome.keyIdeas.length > 0 ||
    outcome.decisions.length > 0 ||
    outcome.openQuestions.length > 0 ||
    outcome.nextSteps.length > 0
  );
}

/** The slide after a step, staying within the presentation. */
export function stepSlide(slide: number, count: number, step: number): number {
  return Math.min(Math.max(slide + step, 0), Math.max(count - 1, 0));
}
