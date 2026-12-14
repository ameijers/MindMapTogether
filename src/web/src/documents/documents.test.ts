import { describe, expect, it } from 'vitest';
import { ApiError } from '../api/httpApi';
import type { DocumentPassage, SourceRef } from '../map/types';
import { strings } from '../strings';
import { explain, findPassage, webAddress } from './documents';

const passages: readonly DocumentPassage[] = [
  { id: 'p1', text: 'An introduction.', page: 1, section: null },
  {
    id: 'p2',
    text: '## The bridge\n\nOn working days 2,400 cyclists cross it.',
    page: 2,
    section: null,
  },
  { id: 'p3', text: 'The end.', page: 3, section: null },
];

const source = (change: Partial<SourceRef>): SourceRef => ({
  kind: 'Document',
  documentId: 'd',
  title: 'Count.pdf',
  location: null,
  snippet: null,
  url: null,
  ...change,
});

describe('findPassage', () => {
  it('finds the passage with the quote, also when the quote was cut off', () => {
    const snippet = '## The bridge\n\nOn working days 2,400…';
    expect(findPassage(passages, source({ snippet, passageId: 'p2' }))).toBe(1);
  });

  it('follows the quote when the document was read again and the passages moved', () => {
    expect(findPassage(passages, source({ snippet: '2,400 cyclists', passageId: 'p1' }))).toBe(1);
  });

  it('marks nothing when the quote is gone', () => {
    expect(findPassage(passages, source({ snippet: 'Other words', passageId: 'p1' }))).toBe(-1);
  });

  it('uses the id when there is no quote', () => {
    expect(findPassage(passages, source({ passageId: 'p3' }))).toBe(2);
    expect(findPassage(passages, source({}))).toBe(-1);
  });
});

describe('webAddress', () => {
  it('only accepts web addresses', () => {
    expect(webAddress('https://example.com')).toBe('https://example.com');
    expect(webAddress('javascript:alert(1)')).toBeNull();
    expect(webAddress(null)).toBeNull();
  });
});

describe('explain', () => {
  it('only passes on what the server wants to say', () => {
    expect(explain(new ApiError(400, 'Too many documents.'))).toBe('Too many documents.');
    expect(explain(new ApiError(502, '<html>'))).toBe(strings.documents.notReached);
    expect(explain(new TypeError('Failed to fetch'))).toBe(strings.documents.notReached);
  });
});
