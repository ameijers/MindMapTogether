import { money } from '../common/money';
import type { RunCounts, RunEndReason } from '../map/types';
import { strings } from '../strings';

/** What a run brought and cost, for example "14 new nodes · 2 risks · 3 rounds · €0.08". */
export function describeResult(
  counts: RunCounts,
  rounds: number,
  cost: number,
  currency: string,
): string {
  const { describe } = strings.runs;
  return [
    counts.nodes + counts.changes === 0 ? describe.nothing : null,
    counts.nodes > 0 ? describe.nodes(counts.nodes) : null,
    counts.risks > 0 ? describe.risks(counts.risks) : null,
    counts.changes > 0 ? describe.changes(counts.changes) : null,
    counts.accepted > 0 ? describe.accepted(counts.accepted) : null,
    rounds > 0 ? describe.rounds(rounds) : null,
    money(cost, currency),
  ]
    .filter((part) => part !== null)
    .join(' · ');
}

/** Why the team stopped, unless it did all of its rounds. */
export function describeEnd(reason: RunEndReason | null): string | null {
  return reason === null || reason === 'RoundsDone' ? null : strings.runs.ends[reason];
}
