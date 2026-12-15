import { describe, expect, it } from 'vitest';
import { mapWith, node } from '../test/mapFixture';
import { allTags, cleanTag, tagOptions, withTag } from './tags';

describe('tags', () => {
  it('lists the tags of the nodes that are on the map', () => {
    const state = mapWith([
      node('a', 'root', { tags: ['risk', 'budget'] }),
      node('b', 'root', { tags: ['budget', 'Q3'] }),
      node('c', 'root', { tags: ['old'], isDeleted: true }),
    ]);
    expect(allTags(state)).toEqual(['budget', 'Q3', 'risk']);
  });

  it('cleans up what somebody types', () => {
    expect(cleanTag('  long   term ')).toBe('long term');
    expect(cleanTag('x'.repeat(60))).toHaveLength(40);
  });

  it('does not add a tag twice', () => {
    expect(withTag(['Budget'], 'budget')).toEqual(['Budget']);
    expect(withTag(['Budget'], ' ')).toEqual(['Budget']);
    expect(withTag(['Budget'], 'risk')).toEqual(['Budget', 'risk']);
  });

  it('offers a new tag first, then the matching ones that are used', () => {
    expect(tagOptions(['budget', 'buyers', 'risk'], ['risk'], 'bu')).toEqual({
      options: ['bu', 'budget', 'buyers'],
      isNew: true,
    });
    expect(tagOptions(['budget'], [], 'Budget')).toEqual({ options: ['budget'], isNew: false });
  });
});
