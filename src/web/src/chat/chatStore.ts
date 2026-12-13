import { createStore, type StoreApi } from 'zustand/vanilla';
import type { ChatMessage, NewChatMessage } from '../map/types';

export interface OutgoingMessage extends NewChatMessage {
  readonly hasFailed: boolean;
}

export interface ChatStoreState {
  /** Oldest first. */
  readonly messages: readonly ChatMessage[];
  /** Own messages that the server has not stored yet. */
  readonly outgoing: readonly OutgoingMessage[];
  readonly hasOlder: boolean;
  readonly isLoading: boolean;
}

export interface ChatStore extends StoreApi<ChatStoreState> {
  readonly send: (message: Omit<NewChatMessage, 'clientMessageId'>) => void;
  readonly resend: (clientMessageId: string) => void;
  readonly discard: (clientMessageId: string) => void;
  readonly receive: (message: ChatMessage) => void;
  readonly loadOlder: () => Promise<void>;
  /** Call this every time the connection has joined the map. */
  readonly connected: () => Promise<void>;
}

export interface ChatStoreOptions {
  readonly send: (message: NewChatMessage) => Promise<ChatMessage>;
  readonly fetchMessages: (before?: string) => Promise<readonly ChatMessage[]>;
}

/** The API returns this many messages at a time, unless it has no more. */
export const messagePageSize = 50;

export function createChatStore(options: ChatStoreOptions): ChatStore {
  const store = createStore<ChatStoreState>(() => ({
    messages: [],
    outgoing: [],
    hasOlder: false,
    isLoading: true,
  }));

  function add(received: readonly ChatMessage[]): void {
    store.setState(({ messages, outgoing }) => {
      const byId = new Map([...messages, ...received].map((message) => [message.id, message]));
      const arrived = new Set(received.map((message) => message.clientMessageId));
      return {
        // Ids start with the time, so their order is the order of the conversation.
        messages: [...byId.values()].sort((a, b) => (a.id < b.id ? -1 : 1)),
        outgoing: outgoing.filter((message) => !arrived.has(message.clientMessageId)),
      };
    });
  }

  async function post(message: NewChatMessage): Promise<void> {
    try {
      add([await options.send(message)]);
    } catch {
      setFailed(message.clientMessageId, true);
    }
  }

  function setFailed(clientMessageId: string, hasFailed: boolean): void {
    store.setState(({ outgoing }) => ({
      outgoing: outgoing.map((message) =>
        message.clientMessageId === clientMessageId ? { ...message, hasFailed } : message,
      ),
    }));
  }

  function resend(clientMessageId: string): void {
    const message = store
      .getState()
      .outgoing.find((item) => item.clientMessageId === clientMessageId);
    if (message?.hasFailed) {
      setFailed(clientMessageId, false);
      const { content, mentions, linkedNodeIds } = message;
      void post({ clientMessageId, content, mentions, linkedNodeIds });
    }
  }

  return Object.assign(store, {
    send: (content: Omit<NewChatMessage, 'clientMessageId'>) => {
      const message = { ...content, clientMessageId: crypto.randomUUID() };
      store.setState(({ outgoing }) => ({
        outgoing: [...outgoing, { ...message, hasFailed: false }],
      }));
      void post(message);
    },
    resend,
    discard: (clientMessageId: string) => {
      store.setState(({ outgoing }) => ({
        outgoing: outgoing.filter((message) => message.clientMessageId !== clientMessageId),
      }));
    },
    receive: (message: ChatMessage) => {
      add([message]);
    },
    loadOlder: async () => {
      const { messages, hasOlder, isLoading } = store.getState();
      const oldest = messages[0];
      if (!hasOlder || isLoading || !oldest) {
        return;
      }
      store.setState({ isLoading: true });
      try {
        const older = await options.fetchMessages(oldest.id);
        add(older);
        store.setState({ hasOlder: older.length >= messagePageSize });
      } catch {
        // The button stays, so it can be tried again.
      } finally {
        store.setState({ isLoading: false });
      }
    },
    connected: async () => {
      try {
        const latest = await options.fetchMessages();
        const known = new Set(store.getState().messages.map((message) => message.id));
        if (known.size === 0 || !latest.some((message) => known.has(message.id))) {
          // The first time, or so much was missed that there would be a hole in between.
          store.setState({ messages: [], hasOlder: latest.length >= messagePageSize });
        }
        add(latest);
      } catch {
        // The next message or reconnect brings another chance.
      } finally {
        store.setState({ isLoading: false });
      }
      for (const message of store.getState().outgoing) {
        resend(message.clientMessageId);
      }
    },
  });
}
