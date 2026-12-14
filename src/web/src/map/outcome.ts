import type { Actor, OperationPayload, Outcome, OutcomeItem, OutcomeSection } from './types';

type SetOutcomeItem = Extract<OperationPayload, { kind: 'SetOutcomeItem' }>;

const listOf = {
  KeyIdeas: 'keyIdeas',
  Decisions: 'decisions',
  OpenQuestions: 'openQuestions',
  NextSteps: 'nextSteps',
} as const satisfies Record<OutcomeSection, keyof Outcome>;

export function emptyOutcome(mapId: string, updatedAt: string): Outcome {
  return {
    mapId,
    summary: '',
    summaryEditedBy: null,
    keyIdeas: [],
    decisions: [],
    openQuestions: [],
    nextSteps: [],
    updatedAt,
  };
}

export function itemsOf(outcome: Outcome, section: OutcomeSection): readonly OutcomeItem[] {
  return outcome[listOf[section]];
}

/** What a person writes is theirs. An empty text gives the summary back to the Builder. */
export function withSummary(outcome: Outcome, summary: string, actor: Actor): Outcome {
  const text = summary.trim();
  return { ...outcome, summary: text, summaryEditedBy: text ? actor : null };
}

export function withItem(outcome: Outcome, payload: SetOutcomeItem, actor: Actor): Outcome {
  const items = itemsOf(outcome, payload.section);
  const text = payload.text.trim();
  if (!text) {
    return outcome;
  }
  const item: OutcomeItem = {
    id: payload.itemId,
    text,
    detail: textOrNull(payload.detail),
    owner: textOrNull(payload.owner),
    dueDate: payload.dueDate ?? null,
    nodeId: items.find(({ id }) => id === payload.itemId)?.nodeId ?? null,
    editedBy: actor,
  };
  return {
    ...outcome,
    [listOf[payload.section]]: items.some(({ id }) => id === item.id)
      ? items.map((other) => (other.id === item.id ? item : other))
      : [...items, item],
  };
}

export function withoutItem(outcome: Outcome, section: OutcomeSection, itemId: string): Outcome {
  const items = itemsOf(outcome, section);
  return items.some(({ id }) => id === itemId)
    ? { ...outcome, [listOf[section]]: items.filter(({ id }) => id !== itemId) }
    : outcome;
}

function textOrNull(text: string | null | undefined): string | null {
  return text?.trim() ? text.trim() : null;
}
