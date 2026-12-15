import type { MapNode, RelationSuggestion } from '../map/types';

/** What the demo Facilitator suggests for a new link: a guess from the types of the two nodes. */
export function demoRelation(from: MapNode, to: MapNode): RelationSuggestion {
  if (to.type === 'Evidence') {
    return { relation: 'Supports', reason: 'The second node looks like evidence for the first.' };
  }
  if (to.type === 'Risk' || from.type === 'Risk') {
    return { relation: 'Contradicts', reason: 'A risk speaks against the other node.' };
  }
  if (from.type === 'Action' || to.type === 'Action' || to.type === 'Decision') {
    return {
      relation: 'DependsOn',
      reason: 'The first can probably only happen after the second.',
    };
  }
  return { relation: 'RelatedTo', reason: 'Both seem to be about the same subject.' };
}
