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

/** The first line of the notes as plain text, for a glance on the card. */
export function notePreview(body: string | null): string | null {
  const line = body
    ?.split('\n')
    .map((text) =>
      text
        .replace(/^\s*(?:[-*+]|\d+\.|#{1,6}|>)\s+/, '')
        .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
        .replace(/[*_`~]/g, '')
        .trim(),
    )
    .find((text) => text.length > 0);
  return line ?? null;
}
