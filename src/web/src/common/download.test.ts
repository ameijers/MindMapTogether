import { describe, expect, it } from 'vitest';
import { fileNameFrom, fileNameOf } from './download';

describe('fileNameFrom', () => {
  it('prefers the encoded name, which can hold every letter', () => {
    expect(
      fileNameFrom(
        'attachment; filename="Caf_ 2026-12-15.md"; filename*=UTF-8\'\'Caf%C3%A9%202026-12-15.md',
      ),
    ).toBe('Café 2026-12-15.md');
  });

  it('uses the plain name when that is all there is', () => {
    expect(fileNameFrom('attachment; filename="Coffee bar 2026-12-15.docx"')).toBe(
      'Coffee bar 2026-12-15.docx',
    );
    expect(fileNameFrom('attachment; filename=map.json')).toBe('map.json');
  });

  it('has no name without the header', () => {
    expect(fileNameFrom(null)).toBeNull();
    expect(fileNameFrom('inline')).toBeNull();
  });
});

describe('fileNameOf', () => {
  const date = new Date('2026-12-15T10:00:00Z');

  it('is the title and the date, like on the server', () => {
    expect(fileNameOf('Coffee bar: for cyclists?', date, 'png')).toBe(
      'Coffee bar for cyclists 2026-12-15.png',
    );
    expect(fileNameOf('Café ünd Brötchen', date, 'svg')).toBe('Café ünd Brötchen 2026-12-15.svg');
  });

  it('has a name when the title has nothing usable, and is not too long', () => {
    expect(fileNameOf('/\\:*?"<>|', date, 'png')).toBe('Map 2026-12-15.png');
    expect(fileNameOf('a'.repeat(100), date, 'png')).toBe(`${'a'.repeat(60)} 2026-12-15.png`);
  });
});
