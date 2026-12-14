import { describe, expect, it } from 'vitest';
import type { Actor, ChatMessage } from '../map/types';
import { alice, bob, critic } from '../test/mapFixture';
import { message } from '../test/testRoom';
import { describeConversation } from './conversation';

const facilitator: Actor = { kind: 'Agent', id: 'facilitator', displayName: 'Facilitator' };
const asked = message('1', {
  author: facilitator,
  runId: 'run1',
  questions: [{ text: 'Who is it for?', options: [] }],
});
const hand = message('1', { author: critic, kind: 'HandRaise', runId: 'run1' });
const waitingAfter = (...messages: ChatMessage[]) => [
  ...describeConversation(messages, alice.id).waiting,
];

describe('describeConversation', () => {
  it('keeps questions open until I answer or the agents go on', () => {
    expect(waitingAfter(asked)).toEqual(['1']);
    // Bob may have answered only for himself, and the Critic spoke in the same round.
    expect(waitingAfter(asked, message('2', { author: bob }))).toEqual(['1']);
    expect(waitingAfter(asked, message('2', { author: critic, runId: 'run1' }))).toEqual(['1']);

    expect(waitingAfter(asked, message('2', { author: alice }))).toEqual([]);
    expect(waitingAfter(asked, message('2', { author: critic, runId: 'run2' }))).toEqual([]);
  });

  it('keeps a hand raised until that agent is asked or has spoken', () => {
    expect(waitingAfter(hand, message('2', { author: alice }))).toEqual(['1']);
    expect(waitingAfter(hand, message('2', { author: alice, mentions: ['critic'] }))).toEqual([]);
    expect(waitingAfter(hand, message('2', { author: critic, runId: 'run2' }))).toEqual([]);
  });

  it('finds the last message of every run, without notices', () => {
    const { runEnds } = describeConversation(
      [
        message('1', { author: facilitator, runId: 'a' }),
        message('2', { author: critic, runId: 'a' }),
        message('3', { kind: 'System', runId: 'a' }),
        message('4', { author: critic, runId: 'b' }),
        message('5'),
      ],
      alice.id,
    );

    expect([...runEnds]).toEqual(['4', '2']);
  });
});
