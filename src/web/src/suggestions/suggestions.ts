import { nodeIdsOf } from '../map/rules';
import { activeLinks, childrenOf, findNode, openChanges, type MapState } from '../map/state';
import type { Actor, NodeType, OperationPayload, Phase } from '../map/types';
import { strings } from '../strings';

/** Something an agent proposes: a node, a link, or a change to what is already there. */
export interface Suggestion {
  readonly id: string;
  readonly kind: 'node' | 'link' | 'change';
  readonly nodeType: NodeType | null;
  readonly agent: Actor;
  readonly runId: string | null;
  readonly title: string;
  /** More about it, for example the new text. */
  readonly detail: string | null;
  readonly nodeIds: readonly string[];
}

const text = strings.suggestions.describe;

/** In the order of the map, so that suggestions for the same branch are together. */
export function openSuggestions(state: MapState): readonly Suggestion[] {
  const labelOf = (id: string) => findNode(state, id)?.label ?? strings.suggestions.unknownNode;
  const result: Suggestion[] = [];

  const visit = (id: string) => {
    for (const node of childrenOf(state, id)) {
      if (node.status === 'Proposed') {
        result.push({
          id: node.id,
          kind: 'node',
          nodeType: node.type,
          agent: node.createdBy,
          runId: node.runId,
          title: node.label,
          detail: text.node(strings.nodeTypes[node.type], labelOf(id)),
          nodeIds: [node.id],
        });
      }
      visit(node.id);
    }
  };
  visit(state.rootNodeId);

  for (const link of activeLinks(state)) {
    if (link.status === 'Proposed') {
      result.push({
        id: link.id,
        kind: 'link',
        nodeType: null,
        agent: link.createdBy,
        runId: link.runId,
        title: text.link(
          labelOf(link.fromId),
          strings.relations[link.relation],
          labelOf(link.toId),
        ),
        detail: null,
        nodeIds: [link.fromId, link.toId],
      });
    }
  }

  for (const change of openChanges(state)) {
    // Has its own place in the room (PhaseSuggestion).
    if (change.payload.kind === 'SetPhase') {
      continue;
    }
    result.push({
      id: change.id,
      kind: 'change',
      nodeType: null,
      agent: change.createdBy,
      runId: change.runId,
      ...describe(change.payload, labelOf),
      nodeIds: nodeIdsOf(change.payload).filter((id) => findNode(state, id)),
    });
  }
  return result;
}

export interface PhaseAdvice {
  readonly id: string;
  readonly phase: Phase;
  readonly agent: Actor;
}

/** What agents say about the next phase, the latest last. */
export function openPhaseSuggestions(state: MapState): readonly PhaseAdvice[] {
  return openChanges(state).flatMap(({ id, payload, createdBy }) =>
    payload.kind === 'SetPhase' ? [{ id, phase: payload.phase, agent: createdBy }] : [],
  );
}

function describe(
  payload: OperationPayload,
  labelOf: (id: string) => string,
): Pick<Suggestion, 'title' | 'detail'> {
  const of = (title: string, detail: string | null = null) => ({ title, detail });
  switch (payload.kind) {
    case 'UpdateNode': {
      const label = labelOf(payload.nodeId);
      const body = payload.body ?? null;
      if (payload.label != null && payload.label !== label) {
        return of(text.rename(label, payload.label), body);
      }
      return payload.nodeType != null
        ? of(text.retype(label, strings.nodeTypes[payload.nodeType]), body)
        : of(text.update(label), body);
    }
    case 'MoveNode':
      return of(text.move(labelOf(payload.nodeId), labelOf(payload.newParentId)));
    case 'DeleteNode':
      return of(text.delete(labelOf(payload.nodeId)));
    case 'DeleteEdge':
      return of(text.deleteLink);
    case 'MergeNodes':
      return of(
        text.merge(payload.nodeIds.map((id) => `“${labelOf(id)}”`).join(', '), payload.label),
      );
    case 'SetPriority':
      return of(
        payload.priority === null
          ? text.clearPriority(labelOf(payload.nodeId))
          : text.priority(labelOf(payload.nodeId), strings.priorities[payload.priority]),
      );
    default:
      return of(text.other);
  }
}

export interface Run {
  readonly id: string | null;
  readonly name: string;
  readonly suggestions: readonly Suggestion[];
}

/** Suggestions together with the others of the same agent run. */
export function groupByRun(suggestions: readonly Suggestion[]): readonly Run[] {
  const runs = new Map<string | null, Suggestion[]>();
  for (const suggestion of suggestions) {
    const run = runs.get(suggestion.runId);
    if (run) {
      run.push(suggestion);
    } else {
      runs.set(suggestion.runId, [suggestion]);
    }
  }
  return [...runs].map(([id, items], index) => ({
    id,
    name: strings.suggestions.runName(
      index + 1,
      [...new Set(items.map((item) => item.agent.displayName))].join(', '),
    ),
    suggestions: items,
  }));
}
