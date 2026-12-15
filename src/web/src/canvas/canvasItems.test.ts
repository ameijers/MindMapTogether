import { describe, expect, it } from 'vitest';
import { layoutMap } from '../map/layoutMap';
import { noFilters } from '../room/uiStore';
import { ghost, link, mapWith, node } from '../test/mapFixture';
import { edgesOf, framesOf, nodeAt, withDragged } from './canvasItems';
import { describeNodes } from './nodeData';
import { between } from './useGlide';

const nodes = [
  node('a', 'root'),
  node('a1', 'a', { type: 'Risk' }),
  node('b', 'root', { order: 1 }),
  ghost('g', 'b'),
];
const state = mapWith(nodes, { edges: [link('link', 'a1', 'b')] });
const options = { sizes: new Map(), collapsed: new Set<string>(), focusId: null };
const layout = layoutMap(state, options);

function placeOf(places: typeof layout, id: string) {
  const place = places.get(id);
  if (!place) {
    throw new Error(`${id} has no place.`);
  }
  return place;
}

describe('withDragged', () => {
  it('moves a node with everything below it, and nothing else', () => {
    const { x, y } = placeOf(layout, 'a');
    const moved = withDragged(layout, { nodeId: 'a', position: { x: x + 10, y: y - 20 } });

    expect(placeOf(moved, 'a1')).toMatchObject({
      x: placeOf(layout, 'a1').x + 10,
      y: placeOf(layout, 'a1').y - 20,
    });
    expect(placeOf(moved, 'b')).toEqual(placeOf(layout, 'b'));
  });
});

describe('nodeAt', () => {
  it('finds the node under the pointer, but not the one that is being dragged', () => {
    const place = placeOf(layout, 'b');

    expect(nodeAt(layout, place, 'a')).toBe('b');
    expect(nodeAt(layout, place, 'b')).toBeNull();
    expect(nodeAt(layout, { x: 9_999, y: 0 }, 'a')).toBeNull();
  });
});

describe('edgesOf', () => {
  const draw = (current = layout, collapsed = options.collapsed, filters = noFilters) =>
    edgesOf(state, current, describeNodes(state, current, collapsed, filters, []));

  it('draws a branch to every node and the cross-links', () => {
    const edges = draw();

    expect(edges.map((edge) => edge.id).sort()).toEqual(
      ['branch-a', 'branch-a1', 'branch-b', 'branch-g', 'link'].sort(),
    );
    // Only a suggestion gets the colour of its agent.
    expect(edges.find((edge) => edge.id === 'branch-g')?.data).toMatchObject({
      suggestedBy: { id: 'critic' },
    });
    expect(edges.find((edge) => edge.id === 'branch-b')?.data).toMatchObject({
      suggestedBy: null,
    });
  });

  it('leaves out a link to a node that is folded away', () => {
    const collapsed = new Set(['a']);

    const edges = draw(layoutMap(state, { ...options, collapsed }), collapsed);

    expect(edges.map((edge) => edge.id)).not.toContain('link');
    expect(edges.map((edge) => edge.id)).not.toContain('branch-a1');
  });

  it('fades what does not match the filters', () => {
    const edges = draw(layout, options.collapsed, { ...noFilters, types: new Set(['Idea']) });

    expect(edges.find((edge) => edge.id === 'branch-a1')?.data).toMatchObject({ isDimmed: true });
    expect(edges.find((edge) => edge.id === 'branch-b')?.data).toMatchObject({ isDimmed: false });
  });
});

describe('groups and extra parents', () => {
  const grouped = mapWith([
    node('a', 'root', {
      groups: [{ id: 'g', label: 'Pair', color: 'Red', nodeIds: ['a2', 'a1'] }],
    }),
    node('a1', 'a', { order: 0 }),
    node('x', 'a', { order: 1 }),
    node('a2', 'a', { order: 2 }),
    node('b', 'root', { order: 1, extraParentIds: ['a1'] }),
  ]);
  const placed = layoutMap(grouped, options);
  const data = describeNodes(grouped, placed, options.collapsed, noFilters, []);

  it('draws one frame around the members of a group, which sit together', () => {
    const [frame, ...others] = framesOf(grouped, placed, data);

    expect(others).toEqual([]);
    expect(frame).toMatchObject({
      groupId: 'g',
      label: 'Pair',
      firstMemberId: 'a2',
      showsLabel: true,
    });
    const inside = (id: string) => {
      const place = placeOf(placed, id);
      return (
        frame !== undefined &&
        Math.abs(place.x - frame.x) < frame.width / 2 &&
        Math.abs(place.y - frame.y) < frame.height / 2
      );
    };
    expect([inside('a1'), inside('a2'), inside('x')]).toEqual([true, true, false]);
  });

  it('gives every member a frame of its own on a radial map', () => {
    const radial = layoutMap(grouped, { ...options, layout: 'Radial' });

    const frames = framesOf(grouped, radial, data, 'Radial');

    expect(frames.map((frame) => [frame.showsLabel, frame.isCompact])).toEqual([
      [true, true],
      [false, true],
    ]);
  });

  it('draws a line with an arrow from an extra parent', () => {
    const edge = edgesOf(grouped, placed, data).find((item) => item.id === 'extra-a1-b');

    expect(edge).toMatchObject({ type: 'branch', source: 'a1', target: 'b' });
    expect(edge?.data).toMatchObject({ isExtra: true });
    expect(edge?.markerEnd).toBeDefined();
  });
});

describe('describeNodes', () => {
  it('counts what is folded away and the risks below a node', () => {
    const data = describeNodes(state, layout, new Set(['a']), noFilters, []);

    expect(data.get('a')).toMatchObject({ canFold: true, hidden: 1, risks: 1 });
    expect(data.get('root')).toMatchObject({ canFold: false, hidden: 0, risks: 1 });
    expect(data.get('b')).toMatchObject({ risks: 0 });
  });

  it('fades the suggestions of an agent that is switched off', () => {
    const filters = { ...noFilters, hiddenAgents: new Set(['critic']) };

    const data = describeNodes(state, layout, options.collapsed, filters, []);

    expect(data.get('g')?.isDimmed).toBe(true);
    expect(data.get('b')?.isDimmed).toBe(false);
  });
});

describe('between', () => {
  it('lets a new node come out of its parent', () => {
    const before = layoutMap(mapWith([node('a', 'root')]), options);

    const start = between(before, layout, 0);

    expect(placeOf(start, 'a1')).toMatchObject({
      x: placeOf(before, 'a').x,
      y: placeOf(before, 'a').y,
    });
    expect(placeOf(between(before, layout, 1), 'a1')).toEqual(placeOf(layout, 'a1'));
  });
});
