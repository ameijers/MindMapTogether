import { describe, expect, it } from 'vitest';
import { mapWith, node } from '../test/mapFixture';
import { formatDue, isOverdue, progressOf, taskOf } from './tasks';

describe('tasks', () => {
  it('counts the actions below a node and how many are done', () => {
    const state = mapWith([
      node('a', 'root', { label: 'Plan' }),
      node('a1', 'a', { type: 'Action', task: { done: true, owner: 'Sam', dueDate: null } }),
      node('a2', 'a', { type: 'Action' }),
      node('a21', 'a2', { type: 'Action', task: { done: true, owner: null, dueDate: null } }),
      node('ghost', 'a', { type: 'Action', status: 'Proposed' }),
      node('b', 'root', { label: 'Idea' }),
    ]);

    const progress = progressOf(state);

    expect(progress.get('a')).toEqual({ done: 2, total: 3 });
    expect(progress.get('a2')).toEqual({ done: 1, total: 1 });
    expect(progress.get('root')).toEqual({ done: 2, total: 3 });
    expect(progress.get('b')).toBeUndefined();
  });

  it('only shows the task of an action', () => {
    const task = { done: true, owner: 'Sam', dueDate: '2027-01-15' };
    expect(taskOf(node('x', 'root', { type: 'Action', task }))).toEqual(task);
    expect(taskOf(node('x', 'root', { type: 'Idea', task }))).toBeNull();
  });

  it('knows when a task is late, the due day still being in time', () => {
    const today = new Date(2027, 0, 15, 18, 0);
    const task = (dueDate: string | null, done = false) => ({ done, owner: null, dueDate });

    expect(isOverdue(task('2027-01-14'), today)).toBe(true);
    expect(isOverdue(task('2027-01-15'), today)).toBe(false);
    expect(isOverdue(task('2027-01-14', true), today)).toBe(false);
    expect(isOverdue(task(null), today)).toBe(false);
    expect(formatDue('2027-01-05', 'en-GB')).toBe('5 Jan');
  });
});
