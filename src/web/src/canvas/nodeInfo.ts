/** What a node card can show besides its label. A personal choice, saved in the browser. */
export const nodeInfoItems = [
  'type',
  'priority',
  'tags',
  'task',
  'progress',
  'sources',
  'risks',
  'messages',
  'changes',
  'notes',
] as const;
export type NodeInfoItem = (typeof nodeInfoItems)[number];
export type NodeInfo = ReadonlySet<NodeInfoItem>;

export const nodeInfoPresets = {
  compact: new Set<NodeInfoItem>(['type']),
  detailed: new Set<NodeInfoItem>(nodeInfoItems),
} as const satisfies Record<string, NodeInfo>;

/** Everything except the start of the notes: how the cards looked before this was a choice. */
export const defaultNodeInfo: NodeInfo = new Set(nodeInfoItems.filter((item) => item !== 'notes'));

const key = 'mindmap.nodeInfo';

export function readNodeInfo(): NodeInfo {
  try {
    const saved: unknown = JSON.parse(localStorage.getItem(key) ?? 'null');
    return Array.isArray(saved)
      ? new Set(nodeInfoItems.filter((item) => saved.includes(item)))
      : defaultNodeInfo;
  } catch {
    // Storage switched off or something else in it: then the standard choice.
    return defaultNodeInfo;
  }
}

export function saveNodeInfo(info: NodeInfo): void {
  try {
    localStorage.setItem(key, JSON.stringify([...info]));
  } catch {
    // Then the choice lasts until the page is closed.
  }
}

export function isSameInfo(a: NodeInfo, b: NodeInfo): boolean {
  return a.size === b.size && [...a].every((item) => b.has(item));
}

/** How much of the notes a card shows when it shows them: the first line, or all of it. */
export const noteLengths = ['short', 'full'] as const;
export type NoteLength = (typeof noteLengths)[number];

const lengthKey = 'mindmap.noteLength';

export function readNoteLength(): NoteLength {
  try {
    const saved = localStorage.getItem(lengthKey);
    return saved === 'full' ? 'full' : 'short';
  } catch {
    return 'short';
  }
}

export function saveNoteLength(length: NoteLength): void {
  try {
    localStorage.setItem(lengthKey, length);
  } catch {
    // Then the choice lasts until the page is closed.
  }
}

/** The lines of the notes with text, as plain text: no Markdown marks or link addresses. */
function plainLines(body: string | null): string[] {
  return (body ?? '')
    .split('\n')
    .map((text) =>
      text
        .replace(/^\s*(?:[-*+]|\d+\.|#{1,6}|>)\s+/, '')
        .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
        .replace(/[*_`~]/g, '')
        .trim(),
    )
    .filter((text) => text.length > 0);
}

/** The first line of the notes as plain text, for a glance on the card. */
export function notePreview(body: string | null): string | null {
  return plainLines(body)[0] ?? null;
}

/** The notes as plain text, one line per line with text; the card cuts it off when it is long. */
export function noteText(body: string | null, length: NoteLength): string | null {
  if (length === 'short') {
    return notePreview(body);
  }
  const lines = plainLines(body);
  return lines.length > 0 ? lines.join('\n') : null;
}
