import { describe, expect, it } from 'vitest';
import { edgesOf, framesOf } from '../canvas/canvasItems';
import { describeNodes } from '../canvas/nodeData';
import { bigSnapshot } from '../demo/bigMap';
import { noFilters } from '../room/uiStore';
import { progressOf } from '../tasks/tasks';
import { alice } from '../test/mapFixture';
import { layoutMap } from './layoutMap';
import { predict } from './rules';
import { fromSnapshot } from './state';
import { allAncestorsOf, childrenInGroups, extraChildrenOf, tidy } from './structure';
import { mapLayouts } from './types';

/** The middle of seven runs, in milliseconds: one slow run doesn't count. */
function timeOf(run: () => unknown): number {
  const times = Array.from({ length: 7 }, () => {
    const start = performance.now();
    run();
    return performance.now() - start;
  }).sort((a, b) => a - b);
  return times[3] ?? 0;
}

/**
 * A map of 500 nodes, with groups, extra parents, links, tasks and suggestions, has to stay smooth.
 * The limits are about twenty times what a laptop needs, so that they only catch real slowness, such
 * as work that grows with the square of the number of nodes.
 */
describe('a map of 500 nodes', () => {
  const state = fromSnapshot(bigSnapshot('map'));
  const options = { sizes: new Map(), collapsed: new Set<string>(), focusId: null };
  const layout = layoutMap(state, options);
  const emphasis = { selectedId: 'm3t2', matches: new Set<string>(), branchColors: true };
  const data = describeNodes(state, layout, new Set(), noFilters, [], emphasis);

  it('is that large', () => {
    expect(Object.keys(state.nodes)).toHaveLength(500);
  });

  it.each(mapLayouts)('is laid out %s quickly', (kind) => {
    expect(timeOf(() => layoutMap(state, { ...options, layout: kind }))).toBeLessThan(150);
  });

  it('is drawn quickly: what each node shows, its frames and its lines', () => {
    const drawing = timeOf(() => {
      const shown = describeNodes(state, layout, new Set(), noFilters, [], emphasis);
      framesOf(state, layout, shown);
      edgesOf(state, layout, shown, 'm3t2');
      progressOf(state);
    });

    expect(drawing).toBeLessThan(40);
    expect(data.size).toBeGreaterThan(400);
  });

  it('has a quick outline, also with groups and extra parents', () => {
    const outline = timeOf(() => {
      for (const id of Object.keys(state.nodes)) {
        childrenInGroups(state, id);
        extraChildrenOf(state, id);
      }
    });

    expect(outline).toBeLessThan(80);
  });

  it('shows the result of a change at once', () => {
    const change = timeOf(() => {
      predict(state, { kind: 'AddNode', nodeId: 'x', parentId: 'm1t1', label: 'X' }, alice);
      predict(state, { kind: 'MoveNode', nodeId: 'm1t1', newParentId: 'm2' }, alice);
      tidy(state);
      for (const node of Object.values(state.nodes)) {
        allAncestorsOf(state, node);
      }
    });

    expect(change).toBeLessThan(20);
  });
});
