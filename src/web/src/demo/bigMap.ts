import { emptyOutcome } from '../map/outcome';
import type { Actor, MapLink, MapNode, Snapshot } from '../map/types';

const created = '2026-01-01T10:00:00Z';
const person: Actor = { kind: 'Human', id: 'me', displayName: 'Robin Peters' };
const explorer: Actor = { kind: 'Agent', id: 'explorer', displayName: 'Explorer' };

/**
 * A map of about 500 nodes, the size that phase 1 must handle well: 8 main branches of 6 topics with
 * about 9 ideas each, groups, nodes under a second parent, links, tasks and open suggestions. For the
 * performance tests and for demo.html?big.
 */
export function bigSnapshot(mapId: string, size = 500): Snapshot {
  const node = (id: string, parentId: string | null, change: Partial<MapNode> = {}): MapNode => ({
    id,
    mapId,
    parentId,
    label: id,
    body: null,
    type: 'Idea',
    status: 'Accepted',
    createdBy: person,
    sources: [],
    priority: null,
    manualPosition: null,
    order: 0,
    tags: [],
    runId: null,
    isDeleted: false,
    ...change,
  });

  const nodes: MapNode[] = [node('root', null, { label: 'Five hundred nodes' })];
  const mains = Array.from({ length: 8 }, (_, m) => `m${String(m)}`);
  mains.forEach((id, order) => nodes.push(node(id, 'root', { label: `Main branch ${id}`, order })));
  const topics = mains.flatMap((main) =>
    Array.from({ length: 6 }, (_, t) => `${main}t${String(t)}`),
  );
  topics.forEach((id, t) => {
    nodes.push(node(id, id.slice(0, 2), { label: `Topic ${id} with a longer label`, order: t }));
  });

  const ghosts = 20;
  const links: MapLink[] = [];
  for (let i = 0; nodes.length < size - ghosts; i++) {
    const id = `n${String(i)}`;
    nodes.push(
      node(id, topics[i % topics.length] ?? 'root', {
        label: `Idea ${String(i)} about something that matters`,
        order: i,
        type: i % 7 === 0 ? 'Action' : i % 5 === 0 ? 'Risk' : 'Idea',
        tags: i % 9 === 0 ? ['later'] : [],
        task: i % 7 === 0 ? { done: i % 2 === 0, owner: 'Robin', dueDate: '2027-01-31' } : null,
        // Every 25th idea is also under the next topic.
        extraParentIds: i % 25 === 0 ? [topics[(i + 1) % topics.length] ?? 'root'] : null,
      }),
    );
    if (i % 15 === 0 && i > 0) {
      links.push({
        id: `l${String(i)}`,
        mapId,
        fromId: id,
        toId: `n${String(i - 14)}`,
        relation: 'RelatedTo',
        status: 'Accepted',
        createdBy: person,
        runId: null,
        isDeleted: false,
      });
    }
  }

  // A group of three on every other topic.
  const grouped = nodes.map((item) => {
    const index = topics.indexOf(item.id);
    if (index < 0 || index % 2 !== 0) {
      return item;
    }
    const members = nodes
      .filter((child) => child.parentId === item.id)
      .slice(0, 3)
      .map((child) => child.id);
    return {
      ...item,
      groups: [{ id: `g${item.id}`, label: 'Together', color: 'Teal' as const, nodeIds: members }],
    };
  });

  const suggestions = Array.from({ length: ghosts }, (_, i) =>
    node(`ghost${String(i)}`, topics[i] ?? 'root', {
      label: `Suggestion ${String(i)}`,
      status: 'Proposed',
      createdBy: explorer,
    }),
  );

  return {
    mapId,
    version: 1,
    rootNodeId: 'root',
    phase: 'Converge',
    nodes: [...grouped, ...suggestions],
    edges: links,
    proposedChanges: [],
    outcome: emptyOutcome(mapId, created),
  };
}
