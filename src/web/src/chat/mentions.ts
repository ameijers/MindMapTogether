import type { Element, ElementContent, Root } from 'hast';
import { agents } from '../agents/agents';
import type { Actor, MapInfo } from '../map/types';

/** Somebody who can be addressed in a message. */
export interface Mentionable {
  readonly actor: Actor;
  readonly name: string;
  readonly role: string;
}

export function mentionablesOf(info: MapInfo): readonly Mentionable[] {
  const enabled = new Set(info.settings.enabledAgents);
  return [
    ...info.members.map(({ userId, displayName }) => ({
      actor: { kind: 'Human' as const, id: userId, displayName },
      name: displayName,
      role: '',
    })),
    ...agents
      .filter((agent) => enabled.size === 0 || enabled.has(agent.id))
      .map(({ id, name, role }) => ({
        actor: { kind: 'Agent' as const, id, displayName: name },
        name,
        role,
      })),
  ];
}

export interface MentionQuery {
  /** Where the @ is. */
  readonly start: number;
  readonly matches: readonly Mentionable[];
}

/** Is somebody typing a name right before the cursor? */
export function findQuery(
  text: string,
  caret: number,
  people: readonly Mentionable[],
): MentionQuery | null {
  const start = text.lastIndexOf('@', caret - 1);
  if (start < 0 || (start > 0 && !/\s/.test(text.charAt(start - 1)))) {
    return null;
  }
  const query = text.slice(start + 1, caret).toLowerCase();
  const matches = people.filter(({ name }) => {
    const known = name.toLowerCase();
    // Also on a last name.
    return known.startsWith(query) || known.includes(` ${query}`);
  });
  // A name that is complete needs no more help.
  return matches.length === 0 || matches.some(({ name }) => name.toLowerCase() === query.trimEnd())
    ? null
    : { start, matches };
}

/** The ids of everybody who is mentioned in a message. */
export function mentionsIn(text: string, people: readonly Mentionable[]): readonly string[] {
  const found = new Set<string>();
  for (const part of split(text, people)) {
    if (part.person) {
      found.add(part.person.actor.id);
    }
  }
  return [...found];
}

interface Part {
  readonly text: string;
  readonly person: Mentionable | null;
}

function split(text: string, people: readonly Mentionable[]): readonly Part[] {
  if (people.length === 0) {
    return [{ text, person: null }];
  }
  // The longest name first, so that "@Ann Lee" does not become a mention of Ann.
  const names = people
    .map(({ name }) => name)
    .sort((a, b) => b.length - a.length)
    .map((name) => name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
  const pattern = new RegExp(`(?<![\\p{L}\\d])(@(?:${names.join('|')}))(?![\\p{L}\\d])`, 'giu');
  return text.split(pattern).map((part) => ({
    text: part,
    person: part.startsWith('@')
      ? (people.find(({ name }) => `@${name}`.toLowerCase() === part.toLowerCase()) ?? null)
      : null,
  }));
}

/** Plugin for react-markdown that makes mentions stand out. */
export function rehypeMentions(people: readonly Mentionable[]) {
  function visit(parent: Root | Element): void {
    // "@Critic" in a piece of code is code.
    if (parent.type === 'element' && parent.tagName === 'code') {
      return;
    }
    parent.children = (parent.children as ElementContent[]).flatMap((child) => {
      if (child.type === 'element') {
        visit(child);
      }
      return child.type !== 'text'
        ? [child]
        : split(child.value, people).map((part): ElementContent =>
            part.person
              ? {
                  type: 'element',
                  tagName: 'strong',
                  properties: { dataMention: part.person.actor.id },
                  children: [{ type: 'text', value: part.text }],
                }
              : { type: 'text', value: part.text },
          );
    });
  }
  return () => visit;
}
