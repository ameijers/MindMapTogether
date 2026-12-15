import { limits, type NewNode } from '../map/types';

export interface ListLine {
  readonly label: string;
  /** How far the line is indented, in spaces; a tab counts as four. */
  readonly indent: number;
}

const tabWidth = 4;
// "- ", "* ", "+ ", "• ", "1. ", "1) " and a task box after it: "- [ ] ".
const marker = /^(?:[-*+•]|\d{1,3}[.)])\s+(?:\[[ xX]\]\s+)?/;
const heading = /^#{1,6}\s+/;

/** The lines of a pasted text that have something on them. */
export function readList(text: string): ListLine[] {
  return text
    .split(/\r\n|\r|\n/)
    .map((line) => {
      const space = /^[\t ]*/.exec(line)?.[0] ?? '';
      const indent = space.replaceAll('\t', ' '.repeat(tabWidth)).length;
      const label = line
        .slice(space.length)
        .replace(heading, '')
        .replace(marker, '')
        .trim()
        .slice(0, limits.label);
      return { label, indent };
    })
    .filter((line) => line.label.length > 0);
}

/**
 * Turns the lines into new nodes. A line goes below the nearest line above it that is indented less.
 * Lines at the outer level get no parent: they go below the node where the list is pasted.
 */
export function toNewNodes(lines: readonly ListLine[], newId: () => string): NewNode[] {
  const open: { indent: number; nodeId: string }[] = [];
  return lines.map((line) => {
    while ((open.at(-1)?.indent ?? -1) >= line.indent) {
      open.pop();
    }
    const node: NewNode = {
      nodeId: newId(),
      parentId: open.at(-1)?.nodeId ?? null,
      label: line.label,
    };
    open.push({ indent: line.indent, nodeId: node.nodeId });
    return node;
  });
}

/** A text is a list when it has more than one line. One line is pasted as text. */
export function isList(text: string): boolean {
  return readList(text).length > 1;
}
