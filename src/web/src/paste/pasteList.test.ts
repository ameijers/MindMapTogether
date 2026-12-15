import { describe, expect, it } from 'vitest';
import { isList, readList, toNewNodes } from './pasteList';

function tree(text: string): string[] {
  let next = 0;
  const nodes = toNewNodes(readList(text), () => `n${String(++next)}`);
  const labels = new Map(nodes.map((node) => [node.nodeId, node.label]));
  return nodes.map(
    (node) => `${node.parentId ? (labels.get(node.parentId) ?? '?') : '-'} > ${node.label}`,
  );
}

describe('pasted lists', () => {
  it('uses tabs for depth', () => {
    expect(tree('Food\n\tBread\n\t\tRye\n\tCheese\nPlace')).toEqual([
      '- > Food',
      'Food > Bread',
      'Bread > Rye',
      'Food > Cheese',
      '- > Place',
    ]);
  });

  it('uses spaces, bullets and numbers, and skips empty lines', () => {
    expect(tree('- Food\n  * Bread\n\n    1. Rye\n  2) Cheese\n+ Place\n')).toEqual([
      '- > Food',
      'Food > Bread',
      'Bread > Rye',
      'Food > Cheese',
      '- > Place',
    ]);
  });

  it('copes with mixed and uneven indentation', () => {
    expect(tree('  Food\n\tBread\n   Cheese\nPlace\n      Deep')).toEqual([
      '- > Food',
      'Food > Bread',
      'Food > Cheese',
      '- > Place',
      'Place > Deep',
    ]);
  });

  it('removes task boxes, headings and Windows line ends, and shortens long lines', () => {
    const lines = readList(`# Plan\r\n- [ ] Call\r\n- [x] Mail\r\n${'x'.repeat(300)}`);
    expect(lines.map((line) => (line.label.length > 20 ? line.label.length : line.label))).toEqual([
      'Plan',
      'Call',
      'Mail',
      200,
    ]);
  });

  it('is only a list with more than one line', () => {
    expect(isList('One idea')).toBe(false);
    expect(isList('One idea\n\n')).toBe(false);
    expect(isList('One\nTwo')).toBe(true);
  });
});
