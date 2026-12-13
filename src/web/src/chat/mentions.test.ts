import { describe, expect, it } from 'vitest';
import { findQuery, mentionsIn, type Mentionable } from './mentions';

const person = (id: string, name: string): Mentionable => ({
  actor: { kind: 'Human', id, displayName: name },
  name,
  role: '',
});
const people = [person('1', 'Ann'), person('2', 'Ann Lee'), person('3', 'Zoë (Sales)')];

describe('mentionsIn', () => {
  it.each([
    ['Hi @Ann', ['1']],
    ['Hi @ann lee, and @Ann', ['2', '1']],
    ['@Zoë (Sales) knows', ['3']],
    ['ann@ann.example or @Anna', []],
    ['nobody', []],
  ])('finds the people in "%s"', (text, expected) => {
    expect(mentionsIn(text, people)).toEqual(expected);
  });
});

describe('findQuery', () => {
  const names = (text: string, caret = text.length) =>
    findQuery(text, caret, people)?.matches.map(({ name }) => name) ?? null;

  it('starts at the @ and narrows down', () => {
    expect(names('@')).toHaveLength(3);
    expect(names('Hi @an')).toEqual(['Ann', 'Ann Lee']);
    // Also on a last name.
    expect(names('Hi @le')).toEqual(['Ann Lee']);
  });

  it('looks only at what is before the cursor', () => {
    expect(names('@z and more', 2)).toEqual(['Zoë (Sales)']);
    expect(names('@z and more')).toBeNull();
  });

  it('stays away from e-mail addresses', () => {
    expect(names('me@an')).toBeNull();
  });
});
