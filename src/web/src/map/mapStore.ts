import { createStore, type StoreApi } from 'zustand/vanilla';
import { predict } from './rules';
import { fromSnapshot, withChanges, type MapState } from './state';
import type {
  Actor,
  Operation,
  OperationPage,
  OperationPayload,
  OperationRejection,
  Snapshot,
} from './types';

export interface PendingOperation {
  readonly clientOpId: string;
  readonly payload: OperationPayload;
  readonly purpose: 'change' | 'undo' | 'redo';
}

/** The connection was lost. The operation is sent again when it is back. */
export class OfflineError extends Error {}

export interface MapStoreOptions {
  readonly me: Actor;
  /** Throws an OfflineError when there is no connection, and another error when it was refused. */
  readonly send: (operation: PendingOperation, baseVersion: number) => Promise<void>;
  readonly fetchOperations: (sinceVersion: number) => Promise<OperationPage>;
  readonly fetchSnapshot: () => Promise<Snapshot>;
  readonly onRejected: (payload: OperationPayload, rejection: RejectionInfo) => void;
  /** For tests. */
  readonly delay?: (milliseconds: number) => Promise<void>;
  readonly createId?: () => string;
}

export type RejectionInfo = Pick<OperationRejection, 'reason' | 'message'>;

export interface MapStoreState {
  /** What the server has confirmed. Null until the map has been loaded. */
  readonly confirmed: MapState | null;
  /** Own operations that the server has not confirmed yet, in the order they were made. */
  readonly pending: readonly PendingOperation[];
  /** What to show: the confirmed state with the pending operations on top. */
  readonly view: MapState | null;
  /** Ids of own operations that can be undone; the last one first in line. */
  readonly undoable: readonly string[];
  readonly redoable: readonly string[];
  /** True while missed changes cannot be fetched. */
  readonly isBehind: boolean;
}

export interface MapStore extends StoreApi<MapStoreState> {
  readonly submit: (payload: OperationPayload) => void;
  readonly undo: () => void;
  readonly redo: () => void;
  readonly receive: (operation: Operation) => void;
  readonly receiveRejection: (rejection: OperationRejection) => void;
  /** Call this every time the connection has joined the map. */
  readonly connected: () => Promise<void>;
  readonly dispose: () => void;
}

const sendRetryDelays = [2_000, 5_000, 12_000] as const;
const syncRetryDelay = 5_000;
const maxUndo = 100;

/**
 * The state of one map. Own changes are shown at once and stay in a list until the server confirms
 * or rejects them. Because the view is always calculated from the confirmed state, taking a change
 * back needs no reverse operation: it is left out of the calculation.
 */
export function createMapStore(options: MapStoreOptions): MapStore {
  const {
    me,
    delay = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms)),
    createId = () => crypto.randomUUID(),
  } = options;

  const store = createStore<MapStoreState>(() => ({
    confirmed: null,
    pending: [],
    view: null,
    undoable: [],
    redoable: [],
    isBehind: false,
  }));

  /** Operations that came in before the ones that precede them. */
  let waiting: Operation[] = [];
  const sent = new Set<string>();
  let isSending = false;
  let synchronising: Promise<void> | null = null;
  let isDisposed = false;

  function update(confirmed: MapState | null, pending: readonly PendingOperation[]): void {
    store.setState({
      confirmed,
      pending,
      view: pending.reduce<MapState | null>(
        (state, operation) => state && predict(state, operation.payload, me),
        confirmed,
      ),
    });
  }

  function enqueue(payload: OperationPayload, purpose: PendingOperation['purpose']): void {
    const { confirmed, pending } = store.getState();
    if (!confirmed) {
      return;
    }
    update(confirmed, [...pending, { clientOpId: createId(), payload, purpose }]);
    void sendPending();
  }

  /** One at a time, so that they arrive in order even when one has to be sent again. */
  async function sendPending(): Promise<void> {
    if (isSending) {
      return;
    }
    isSending = true;
    let attempt = 0;
    try {
      for (;;) {
        const { pending, confirmed } = store.getState();
        const next = pending.find((operation) => !sent.has(operation.clientOpId));
        if (!next || !confirmed || isDisposed) {
          return;
        }
        // Before sending: after a reconnect this is cleared, also when the call is still going on.
        sent.add(next.clientOpId);
        try {
          await options.send(next, confirmed.version);
          attempt = 0;
        } catch (error) {
          if (error instanceof OfflineError) {
            return;
          }
          const wait = sendRetryDelays[attempt];
          if (wait === undefined) {
            attempt = 0;
            drop(next.clientOpId, { reason: 'NotSent', message: messageOf(error) });
          } else {
            attempt += 1;
            await delay(wait);
            sent.delete(next.clientOpId);
          }
        }
      }
    } finally {
      isSending = false;
    }
  }

  function drop(clientOpId: string | null, rejection: RejectionInfo): void {
    const { confirmed, pending } = store.getState();
    const rejected = pending.find((operation) => operation.clientOpId === clientOpId);
    if (!rejected) {
      return;
    }
    sent.delete(rejected.clientOpId);
    update(
      confirmed,
      pending.filter((operation) => operation !== rejected),
    );
    options.onRejected(rejected.payload, rejection);
  }

  /** Takes an operation off the pending list when it is one of ours. */
  function settle(operation: Operation): readonly PendingOperation[] {
    const { pending, undoable, redoable } = store.getState();
    const own = pending.find((item) => item.clientOpId === operation.clientOpId);
    if (!own) {
      return pending;
    }
    sent.delete(own.clientOpId);
    if (own.purpose === 'undo') {
      store.setState({ redoable: [...redoable, operation.id] });
    } else {
      store.setState({
        undoable: [...undoable, operation.id].slice(-maxUndo),
        redoable: own.purpose === 'change' ? [] : redoable,
      });
    }
    return pending.filter((item) => item !== own);
  }

  /** Returns false when operations before this one are missing. */
  function apply(operation: Operation): boolean {
    const { confirmed } = store.getState();
    if (!confirmed || operation.seq > confirmed.version + 1) {
      return false;
    }
    // An older one is the answer to something that we had sent twice.
    const isNew = operation.seq === confirmed.version + 1;
    update(
      isNew ? withChanges(confirmed, operation.seq, operation.changes) : confirmed,
      settle(operation),
    );
    return true;
  }

  function applyWaiting(): void {
    waiting.sort((a, b) => a.seq - b.seq);
    waiting = waiting.filter((operation) => !apply(operation));
  }

  async function loadSnapshot(): Promise<void> {
    const snapshot = await options.fetchSnapshot();
    update(fromSnapshot(snapshot), store.getState().pending);
  }

  async function fetchMissing(): Promise<void> {
    for (;;) {
      const version = store.getState().confirmed?.version ?? 0;
      const page = await options.fetchOperations(version);
      if (!page.operations.every(apply)) {
        throw new Error('The operations do not follow each other.');
      }
      if (!page.hasMore) {
        return;
      }
      if (page.operations.length === 0) {
        throw new Error('The server announced more operations but sent none.');
      }
    }
  }

  function synchronise(): Promise<void> {
    synchronising ??= (async () => {
      try {
        while (!isDisposed) {
          try {
            if (store.getState().confirmed) {
              try {
                await fetchMissing();
              } catch {
                await loadSnapshot();
              }
            } else {
              await loadSnapshot();
            }
            applyWaiting();
            if (waiting.length > 0) {
              throw new Error('The server does not know the latest operations yet.');
            }
            store.setState({ isBehind: false });
            return;
          } catch {
            store.setState({ isBehind: true });
            await delay(syncRetryDelay);
          }
        }
      } finally {
        synchronising = null;
      }
    })();
    return synchronising;
  }

  return Object.assign(store, {
    submit: (payload: OperationPayload) => {
      enqueue(payload, 'change');
    },
    undo: () => {
      const operationId = store.getState().undoable.at(-1);
      if (operationId !== undefined) {
        store.setState((state) => ({ undoable: state.undoable.slice(0, -1) }));
        enqueue({ kind: 'Undo', operationId }, 'undo');
      }
    },
    redo: () => {
      // Undoing an undo.
      const operationId = store.getState().redoable.at(-1);
      if (operationId !== undefined) {
        store.setState((state) => ({ redoable: state.redoable.slice(0, -1) }));
        enqueue({ kind: 'Undo', operationId }, 'redo');
      }
    },
    receive: (operation: Operation) => {
      if (synchronising || !apply(operation)) {
        waiting.push(operation);
        void synchronise();
      }
    },
    receiveRejection: (rejection: OperationRejection) => {
      drop(rejection.clientOpId, rejection);
    },
    connected: async () => {
      isDisposed = false;
      // What was under way when the connection broke may or may not have arrived. The server
      // recognises the client operation id, so sending it again is safe.
      sent.clear();
      await synchronise();
      void sendPending();
    },
    dispose: () => {
      isDisposed = true;
    },
  });
}

export function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
