import type { ChatMessage } from '../map/types';

export interface Conversation {
  /** Questions and raised hands that nobody has reacted to yet. */
  readonly waiting: ReadonlySet<string>;
  /** The last message of every run. What a run proposed is accepted there, once for all agents. */
  readonly runEnds: ReadonlySet<string>;
}

/** What you can only say about a message by looking at those after it. */
export function describeConversation(messages: readonly ChatMessage[], myId: string): Conversation {
  const waiting = new Set<string>();
  const runEnds = new Set<string>();
  const runs = new Set<string>();
  const runsWithAnswer = new Set<string>();
  const speakers = new Set<string>();
  const mentioned = new Set<string>();

  for (const message of messages.toReversed()) {
    const { id, author, kind, runId, questions } = message;
    if (kind === 'HandRaise') {
      if (!speakers.has(author.id) && !mentioned.has(author.id)) {
        waiting.add(id);
      }
    } else if (questions?.length) {
      // Another agent in the same run does not answer the questions, but a later run does.
      const isFollowed = [...runsWithAnswer].some((other) => other !== runId);
      if (!speakers.has(myId) && !isFollowed) {
        waiting.add(id);
      }
    }

    if (kind === 'System') {
      continue;
    }
    if (runId !== null && !runs.has(runId)) {
      runs.add(runId);
      runEnds.add(id);
    }
    // The result of a run is not an answer to anybody.
    if (kind !== 'HandRaise' && kind !== 'Checkpoint') {
      speakers.add(author.id);
      if (runId !== null) {
        runsWithAnswer.add(runId);
      }
    }
    message.mentions.forEach((mention) => mentioned.add(mention));
  }
  return { waiting, runEnds };
}
