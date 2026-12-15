import { findNode, type MapState } from '../map/state';
import { allAncestorsOf } from '../map/structure';
import type { MapNode, NodeTask } from '../map/types';

/** The task of an action; other nodes have none, even when they kept one from when they were. */
export function taskOf(node: MapNode): NodeTask | null {
  return node.type === 'Action' ? (node.task ?? null) : null;
}

export function isDone(node: MapNode): boolean {
  return taskOf(node)?.done ?? false;
}

export interface Progress {
  readonly done: number;
  readonly total: number;
}

/**
 * For every node: how many accepted actions are below it, and how many of them are done. A task that
 * is under two nodes counts for both, but only once for a node above both.
 */
export function progressOf(state: MapState): ReadonlyMap<string, Progress> {
  const result = new Map<string, Progress>();
  for (const id of Object.keys(state.nodes)) {
    const node = findNode(state, id);
    if (node?.type === 'Action' && node.status === 'Accepted') {
      for (const ancestor of allAncestorsOf(state, node)) {
        const { done, total } = result.get(ancestor.id) ?? { done: 0, total: 0 };
        result.set(ancestor.id, { done: done + (isDone(node) ? 1 : 0), total: total + 1 });
      }
    }
  }
  return result;
}

/** yyyy-mm-dd as a day of the calendar, without a time zone moving it to another day. */
function dayOf(date: string): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  return match ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : null;
}

export function formatDue(date: string, locale?: string): string {
  const day = dayOf(date);
  return day
    ? new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short' }).format(day)
    : date;
}

/** Past its date and not done. The due day itself still counts as in time. */
export function isOverdue(task: NodeTask | null, today = new Date()): boolean {
  const day = task?.dueDate ? dayOf(task.dueDate) : null;
  if (!task || task.done || !day) {
    return false;
  }
  const start = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  return day < start;
}
