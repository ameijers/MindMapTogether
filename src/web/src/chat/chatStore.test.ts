import { describe, expect, it, vi } from 'vitest';
import type { ChatMessage, MessageDelta, NewChatMessage } from '../map/types';
import { critic } from '../test/mapFixture';
import { message } from '../test/testRoom';
import { createChatStore, messagePageSize } from './chatStore';

const page = (from: number, count = messagePageSize) =>
  Array.from({ length: count }, (_, index) => message(String(from + index).padStart(4, '0')));

function create(pages: readonly (readonly ChatMessage[])[]) {
  const fetchMessages = vi.fn<(before?: string) => Promise<readonly ChatMessage[]>>();
  for (const items of pages) {
    fetchMessages.mockResolvedValueOnce(items);
  }
  const send = vi.fn((sent: NewChatMessage) => Promise.resolve(message('9999', { ...sent })));
  const chat = createChatStore({ send, fetchMessages });
  return { chat, send, fetchMessages, ids: () => chat.getState().messages.map((item) => item.id) };
}

const piece = (
  offset: number,
  delta: string,
  change: Partial<MessageDelta> = {},
): MessageDelta => ({
  mapId: 'map',
  messageId: '0100',
  author: critic,
  offset,
  delta,
  isCancelled: false,
  ...change,
});

describe('a message that an agent is writing', () => {
  async function write(...pieces: MessageDelta[]) {
    const created = create([[], []]);
    await created.chat.connected();
    pieces.forEach(created.chat.receiveDelta);
    return { ...created, texts: () => created.chat.getState().unfinished.map(({ text }) => text) };
  }

  it('grows piece by piece, until the complete one takes its place', async () => {
    const { chat, ids, texts } = await write(piece(0, ''));
    expect(texts()).toEqual(['']);

    chat.receiveDelta(piece(0, 'Too '));
    chat.receiveDelta(piece(4, 'low'));
    expect(texts()).toEqual(['Too low']);

    chat.receive(message('0100', { content: 'Too low.' }));
    chat.receiveDelta(piece(7, '.'));
    expect(texts()).toEqual([]);
    expect(ids()).toEqual(['0100']);
  });

  it('disappears when no message will follow', async () => {
    const { texts } = await write(piece(0, 'Too'), piece(0, '', { isCancelled: true }));

    expect(texts()).toEqual([]);
  });

  it('never shows a text with a hole in it', async () => {
    const { texts } = await write(piece(0, 'Too '), piece(8, 'for this'));

    expect(texts()).toEqual(['Too ']);
  });

  it('continues from what the server says after a reconnect', async () => {
    const { chat, texts } = await write(piece(0, 'Too '));

    const connecting = chat.connected(piece(0, 'Too low'));
    chat.receiveDelta(piece(7, ' for this'));
    await connecting;
    expect(texts()).toEqual(['Too low for this']);

    await chat.connected(null);
    expect(texts()).toEqual([]);
  });
});

describe('chatStore', () => {
  it('loads older messages page by page', async () => {
    const { chat, fetchMessages, ids } = create([page(50), page(0, 10)]);

    await chat.connected();
    expect(chat.getState().hasOlder).toBe(true);
    await chat.loadOlder();

    expect(fetchMessages).toHaveBeenLastCalledWith('0050');
    expect(ids()).toHaveLength(60);
    expect(ids()[0]).toBe('0000');
    expect(chat.getState().hasOlder).toBe(false);
  });

  it('shows a message once, however often it arrives', async () => {
    const { chat, ids } = create([page(0, 2)]);
    await chat.connected();

    chat.receive(message('0005'));
    chat.receive(message('0003'));
    chat.receive(message('0005'));

    expect(ids()).toEqual(['0000', '0001', '0003', '0005']);
  });

  it('replaces an own message by the one the server has stored', async () => {
    const { chat, ids } = create([[]]);
    await chat.connected();

    chat.send({ content: 'Hello', mentions: [], linkedNodeIds: [] });
    expect(chat.getState().outgoing).toHaveLength(1);
    await vi.waitUntil(() => chat.getState().outgoing.length === 0);

    expect(ids()).toEqual(['9999']);
  });

  it('leaves no hole after being away for long', async () => {
    const { chat, ids } = create([page(0, 10), page(200)]);
    await chat.connected();

    await chat.connected();

    // The old ones can be loaded again, together with what is in between.
    expect(ids()[0]).toBe('0200');
    expect(chat.getState().hasOlder).toBe(true);
  });

  it('keeps what is there after being away for a moment', async () => {
    const { chat, ids } = create([page(0, 10), page(8, 4)]);
    await chat.connected();

    await chat.connected();

    expect(ids()).toHaveLength(12);
  });

  it('sends again what failed while there was no connection', async () => {
    const { chat, send } = create([[], []]);
    await chat.connected();
    send.mockRejectedValueOnce(new Error('No connection'));
    chat.send({ content: 'Hello', mentions: [], linkedNodeIds: [] });
    await vi.waitUntil(() => chat.getState().outgoing[0]?.hasFailed);

    await chat.connected();
    await vi.waitUntil(() => chat.getState().outgoing.length === 0);

    expect(send).toHaveBeenCalledTimes(2);
  });
});
