# ADR 0004: How the web app keeps the state of a map

- **Status:** accepted
- **Source:** README section 14; builds on [ADR 0001](0001-server-authoritative-operation-log.md)

## Context

The server decides what happens to a map, but a change must show at once, without waiting for the answer. In the meantime others change the same map, the server can refuse a change, messages can be missed, and the connection can drop.

## Decision

**1. Two things are stored: the confirmed state and the pending operations.** The confirmed state is what the server has sent. Pending operations are your own, in order, with their `clientOpId`. What you see is the confirmed state with the pending operations applied on top, and is worked out again after every change.

**2. The server's result replaces the prediction.** `OperationApplied` contains the new value of everything that changed. It goes into the confirmed state, and the pending operation with the same `clientOpId` is removed. After `OperationRejected` the pending operation is only removed.

**3. The web app predicts only simple changes:** add, edit, move, position, delete, links, priority, phase, and accepting or rejecting one suggestion. Merge, undo and accepting or rejecting a whole run wait for the server.

**4. Operations are applied strictly in the order of `seq`.** When one is missing, later ones wait while the web app fetches the operations since its version. If that fails, it loads a new snapshot.

**5. After a dropped connection, pending operations are sent again** with the same `clientOpId`. The server applies each of them once.

There is one Zustand store per open map. Selection, filters and what is being typed are in a separate store, because they are never shared or confirmed.

## Reasons

- Rolling back is leaving something out. There is no code that reverses a change, and no order in which answers arrive can leave something behind.
- Changes by others show at once, also while your own are waiting.
- A wrong prediction corrects itself with the server's answer.

## Alternatives considered

- **Change the state directly and reverse it after a rejection:** needs an inverse for every operation, and that inverse can be wrong if somebody else changed the same node in between.
- **No prediction:** much simpler, but typing a branch would wait for the server at every node.
- **Copy all rules of the server:** merge and undo are the most complex rules and are used rarely. A copy would double the work for every change to them.

## Consequences

- Some rules exist twice, in C# and TypeScript. The tests of the web app use the same cases as those of the domain. A difference shows as a change that jumps after the answer, not as wrong data.
- Every change works out the visible state again. Pending operations are few, so this is cheap for maps with hundreds of nodes.
