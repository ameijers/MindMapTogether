import { beforeEach, describe, expect, it } from 'vitest';
import {
  defaultNodeInfo,
  isSameInfo,
  nodeInfoPresets,
  notePreview,
  readNodeInfo,
  saveNodeInfo,
} from './nodeInfo';

describe('nodeInfo', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('shows everything but the notes until somebody chooses', () => {
    expect(readNodeInfo()).toEqual(defaultNodeInfo);
    expect(defaultNodeInfo.has('notes')).toBe(false);
    expect(defaultNodeInfo.has('priority')).toBe(true);
  });

  it('keeps the choice in the browser and ignores what it does not know', () => {
    saveNodeInfo(new Set(['tags', 'notes']));
    expect([...readNodeInfo()]).toEqual(['tags', 'notes']);

    localStorage.setItem('mindmap.nodeInfo', '["tags","colour"]');
    expect([...readNodeInfo()]).toEqual(['tags']);

    localStorage.setItem('mindmap.nodeInfo', 'not json');
    expect(readNodeInfo()).toEqual(defaultNodeInfo);
  });

  it('compares choices regardless of order', () => {
    expect(isSameInfo(new Set(['tags', 'type']), new Set(['type', 'tags']))).toBe(true);
    expect(isSameInfo(nodeInfoPresets.compact, nodeInfoPresets.detailed)).toBe(false);
  });

  it.each([
    ['Plain first line\nSecond', 'Plain first line'],
    ['\n\n- **Bold** item', 'Bold item'],
    ['## A heading', 'A heading'],
    ['See [the plan](https://example.com) now', 'See the plan now'],
    ['1. `code` first', 'code first'],
    ['   \n  ', null],
    [null, null],
  ])('previews %j as %j', (body, preview) => {
    expect(notePreview(body)).toBe(preview);
  });
});
