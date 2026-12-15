import { findNode, type MapState } from '../map/state';

/** Longer tags are cut off; the server allows more, but a tag is a word or two. */
export const maxTagLength = 40;
export const maxTags = 20;

/** A tag as it is kept: without spaces around it or twice in a row. */
export function cleanTag(text: string): string {
  return text.trim().replace(/\s+/g, ' ').slice(0, maxTagLength);
}

/** Every tag on the map, in alphabetical order. */
export function allTags(state: MapState): string[] {
  const tags = new Set<string>();
  for (const id of Object.keys(state.nodes)) {
    for (const tag of findNode(state, id)?.tags ?? []) {
      tags.add(tag);
    }
  }
  return [...tags].sort((a, b) => a.localeCompare(b));
}

/** Adds a tag unless the node has it already, in any mix of capitals. */
export function withTag(tags: readonly string[], tag: string): readonly string[] {
  const clean = cleanTag(tag);
  const known = tags.some((item) => item.toLocaleLowerCase() === clean.toLocaleLowerCase());
  return clean === '' || known || tags.length >= maxTags ? tags : [...tags, clean];
}

/** The tags to offer for what somebody types: first what they typed, then tags that are used. */
export function tagOptions(
  used: readonly string[],
  current: readonly string[],
  query: string,
): { readonly options: readonly string[]; readonly isNew: boolean } {
  const clean = cleanTag(query);
  const lower = clean.toLocaleLowerCase();
  const isTaken = (tag: string) =>
    current.some((item) => item.toLocaleLowerCase() === tag.toLocaleLowerCase());
  const matching = used.filter((tag) => !isTaken(tag) && tag.toLocaleLowerCase().includes(lower));
  const isNew =
    clean !== '' && !isTaken(clean) && !used.some((tag) => tag.toLocaleLowerCase() === lower);
  return { options: isNew ? [clean, ...matching] : matching, isNew };
}
