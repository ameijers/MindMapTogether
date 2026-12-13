import { describe, expect, it, vi } from 'vitest';
import { alice, ghost, node, nodeAdded, snapshot } from '../test/mapFixture';
import { createMapStore, OfflineError, type MapStoreOptions } from './mapStore';
import { findNode } from './state';
import type { Operation, OperationPage, OperationPayload } from './types';

const noChanges = { nodes: [], edges: [], proposedChanges: [], phase: null, outcome: null };

/** A store with a server that answers only when the test says so. */
async function setUp(options: Partial<MapStoreOptions> = {}) {
  let id = 0;
  const send = vi.fn<MapStoreOptions['send']>(() => Promise.resolve());
  const fetchOperations = vi.fn<MapStoreOptions['fetchOperations']>(() =>
    Promise.resolve({ operations: [], hasMore: false }),
  );
  const fetchSnapshot = vi.fn<MapStoreOptions['fetchSnapshot']>(() => Promise.resolve(snapshot()));
  const onRejected = vi.fn<MapStoreOptions['onRejected']>();
  const store = createMapStore({
    me: alice,
    send,
    fetchOperations,
    fetchSnapshot,
    onRejected,
    delay: () => Promise.resolve(),
    createId: () => {
      id += 1;
      return `c${String(id)}`;
    },
    ...options,
  });
  await store.connected();
  const labels = () =>
    Object.values(store.getState().view?.nodes ?? {})
      .filter((item) => !item.isDeleted)
      .map((item) => item.label)
      .sort();
  return { store, send, fetchOperations, fetchSnapshot, onRejected, labels };
}

function add(id: string, parentId = 'root'): OperationPayload {
  return { kind: 'AddNode', nodeId: id, parentId, label: id };
}

const page = (operations: Operation[], hasMore = false): OperationPage => ({ operations, hasMore });
const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

describe('map store', () => {
  it('shows an own change before the server has answered', async () => {
    const { store, send, labels } = await setUp();

    store.submit(add('a'));

    expect(labels()).toEqual(['a', 'root']);
    expect(store.getState().confirmed?.nodes.a).toBeUndefined();
    expect(send).toHaveBeenCalledWith(
      { clientOpId: 'c1', payload: add('a'), purpose: 'change' },
      0,
    );
  });

  it('replaces the prediction by what the server made of it', async () => {
    const { store, labels } = await setUp();
    store.submit(add('a'));

    store.receive(nodeAdded(1, node('a', 'root', { label: 'From server' }), { clientOpId: 'c1' }));

    expect(labels()).toEqual(['From server', 'root']);
    expect(store.getState().pending).toEqual([]);
    expect(store.getState().confirmed?.version).toBe(1);
  });

  it('takes a rejected change back and says why', async () => {
    const { store, onRejected, labels } = await setUp();
    store.submit(add('a'));
    const rejection = { mapId: 'map', clientOpId: 'c1', reason: 'Forbidden', message: 'No.' };

    store.receiveRejection(rejection);

    expect(labels()).toEqual(['root']);
    expect(onRejected).toHaveBeenCalledWith(add('a'), rejection);
  });

  it('keeps later own changes when an earlier one is rejected', async () => {
    const { store, labels } = await setUp();
    store.submit(add('a'));
    store.submit(add('below a', 'a'));
    store.submit(add('b'));

    store.receiveRejection({ mapId: 'map', clientOpId: 'c1', reason: 'Forbidden', message: '' });

    // What was below it cannot be shown either.
    expect(labels()).toEqual(['b', 'root']);
    expect(store.getState().pending).toHaveLength(2);
  });

  it('puts own changes on top of what others do meanwhile', async () => {
    const { store } = await setUp();
    store.receive(nodeAdded(1, node('a', 'root')));
    store.submit({ kind: 'UpdateNode', nodeId: 'a', label: 'Mine' });

    store.receive(nodeAdded(2, node('a', 'root', { label: 'Theirs', body: 'Their text' })));

    const shown = store.getState().view?.nodes.a;
    expect(shown).toMatchObject({ label: 'Mine', body: 'Their text' });
  });

  it('fetches missed operations and applies the waiting one after them', async () => {
    const { store, fetchOperations, labels } = await setUp();
    fetchOperations.mockResolvedValueOnce(page([nodeAdded(1, node('a', 'root'))], true));
    fetchOperations.mockResolvedValueOnce(page([nodeAdded(2, node('b', 'root'))]));

    store.receive(nodeAdded(3, node('c', 'root')));
    expect(labels()).toEqual(['root']);
    await flush();

    expect(labels()).toEqual(['a', 'b', 'c', 'root']);
    expect(fetchOperations.mock.calls).toEqual([[0], [1]]);
    expect(store.getState().confirmed?.version).toBe(3);
  });

  it('keeps what comes in while it is catching up', async () => {
    const { store, fetchOperations, labels } = await setUp();
    let answer: (value: OperationPage) => void = () => undefined;
    fetchOperations.mockReturnValueOnce(
      new Promise((resolve) => {
        answer = resolve;
      }),
    );

    store.receive(nodeAdded(2, node('b', 'root')));
    store.receive(nodeAdded(3, node('c', 'root')));
    answer(page([nodeAdded(1, node('a', 'root')), nodeAdded(2, node('b', 'root'))]));
    await flush();

    expect(labels()).toEqual(['a', 'b', 'c', 'root']);
    expect(fetchOperations).toHaveBeenCalledTimes(1);
  });

  it('loads the whole map again when the missed operations cannot be fetched', async () => {
    const { store, fetchOperations, fetchSnapshot, labels } = await setUp();
    fetchOperations.mockRejectedValueOnce(new Error('gone'));
    fetchSnapshot.mockResolvedValueOnce(
      snapshot({ version: 5, nodes: [node('root', null), node('a', 'root')] }),
    );

    store.receive(nodeAdded(5, node('a', 'root')));
    await flush();

    expect(labels()).toEqual(['a', 'root']);
    expect(store.getState()).toMatchObject({ confirmed: { version: 5 }, isBehind: false });
  });

  it('keeps trying, and says that it is behind, while the server cannot be reached', async () => {
    let retry: () => void = () => undefined;
    const { store, fetchOperations, fetchSnapshot, labels } = await setUp({
      delay: () =>
        new Promise((resolve) => {
          retry = resolve;
        }),
    });
    fetchOperations.mockRejectedValueOnce(new Error('offline'));
    fetchSnapshot.mockRejectedValueOnce(new Error('offline'));

    store.receive(nodeAdded(2, node('b', 'root')));
    await flush();
    expect(store.getState().isBehind).toBe(true);

    fetchOperations.mockResolvedValueOnce(page([nodeAdded(1, node('a', 'root'))]));
    retry();
    await flush();

    expect(labels()).toEqual(['a', 'b', 'root']);
    expect(store.getState().isBehind).toBe(false);
  });

  it('sends unconfirmed changes again after a lost connection, with the same id', async () => {
    const { store, send, labels } = await setUp();
    send.mockRejectedValueOnce(new OfflineError());
    store.submit(add('a'));
    store.submit(add('b'));
    await flush();
    expect(labels()).toEqual(['a', 'b', 'root']);
    expect(send).toHaveBeenCalledTimes(1);

    await store.connected();
    await flush();

    expect(send.mock.calls.map(([operation]) => operation.clientOpId)).toEqual(['c1', 'c1', 'c2']);
  });

  it('recognises a change that had arrived before the connection was lost', async () => {
    const { store, send, fetchOperations, labels } = await setUp();
    store.submit(add('a'));
    await flush();
    send.mockClear();
    fetchOperations.mockResolvedValueOnce(
      page([nodeAdded(1, node('a', 'root'), { clientOpId: 'c1' })]),
    );

    await store.connected();
    await flush();

    expect(send).not.toHaveBeenCalled();
    expect(store.getState().pending).toEqual([]);
    expect(labels()).toEqual(['a', 'root']);
  });

  it('accepts an old operation as the answer to something that was sent twice', async () => {
    const { store, fetchSnapshot } = await setUp();
    fetchSnapshot.mockResolvedValueOnce(snapshot());
    store.submit(add('a'));
    store.receive(nodeAdded(1, node('x', 'root')));
    store.receive(nodeAdded(2, node('y', 'root')));

    store.receive(nodeAdded(1, node('a', 'root'), { clientOpId: 'c1' }));

    expect(store.getState().pending).toEqual([]);
    expect(store.getState().confirmed?.version).toBe(2);
  });

  it('waits and tries again when the server refuses for the moment, in the same order', async () => {
    const { store, send } = await setUp();
    send.mockRejectedValueOnce(new Error('Too many requests.'));

    store.submit(add('a'));
    store.submit(add('b', 'a'));
    await flush();

    expect(send.mock.calls.map(([operation]) => operation.clientOpId)).toEqual(['c1', 'c1', 'c2']);
  });

  it('gives up after a few times', async () => {
    const { store, send, onRejected, labels } = await setUp();
    send.mockRejectedValue(new Error('Too many requests.'));

    store.submit(add('a'));
    await flush();

    expect(send).toHaveBeenCalledTimes(4);
    expect(labels()).toEqual(['root']);
    expect(onRejected).toHaveBeenCalledWith(add('a'), {
      reason: 'NotSent',
      message: 'Too many requests.',
    });
  });

  it('undoes and redoes only own changes, the last one first', async () => {
    const { store, send } = await setUp();
    const payloads = () => send.mock.calls.map(([operation]) => operation.payload);
    store.submit(add('a'));
    store.receive(nodeAdded(1, node('a', 'root'), { clientOpId: 'c1' }));
    store.receive(nodeAdded(2, node('of bob', 'root')));
    await flush();

    store.undo();
    store.undo();
    await flush();
    expect(payloads().slice(1)).toEqual([{ kind: 'Undo', operationId: 'op-1' }]);

    store.receive(nodeAdded(3, node('a', 'root', { isDeleted: true }), { clientOpId: 'c2' }));
    store.redo();
    await flush();
    expect(payloads().slice(2)).toEqual([{ kind: 'Undo', operationId: 'op-3' }]);
  });

  it('cannot redo any more after a new change', async () => {
    const { store } = await setUp();
    store.submit(add('a'));
    store.receive(nodeAdded(1, node('a', 'root'), { clientOpId: 'c1' }));
    store.undo();
    store.receive(nodeAdded(2, node('a', 'root', { isDeleted: true }), { clientOpId: 'c2' }));
    expect(store.getState().redoable).toEqual(['op-2']);

    store.submit(add('b'));
    store.receive(nodeAdded(3, node('b', 'root'), { clientOpId: 'c3' }));

    expect(store.getState().redoable).toEqual([]);
    expect(store.getState().undoable).toEqual(['op-3']);
  });

  it('shows changes of phase and removes what others delete or reject', async () => {
    const { store, fetchSnapshot } = await setUp();
    fetchSnapshot.mockResolvedValueOnce(snapshot());
    store.receive(nodeAdded(1, ghost('g', 'root')));

    store.receive(
      nodeAdded(2, ghost('g', 'root', { status: 'Rejected' }), {
        changes: {
          ...noChanges,
          nodes: [ghost('g', 'root', { status: 'Rejected' })],
          phase: 'Diverge',
        },
      }),
    );

    const view = store.getState().view;
    expect(view?.phase).toBe('Diverge');
    expect(view && findNode(view, 'g')).toBeUndefined();
  });
});
