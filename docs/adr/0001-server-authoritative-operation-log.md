# ADR 0001: Server-authoritative operation log

- **Status:** accepted
- **Source:** README sections 6, 11 and 14

## Context

One to four people and a team of AI agents change the same map at the same time. Everyone must see the same result. We also need undo, history, an audit trail, and agent changes that stay proposals until a human accepts them.

Collaborative editors often use CRDTs (Yjs, Fluid Framework), which let clients merge changes without a central authority. Here the agents run on the server and already write through it.

## Decision

Every change to a map is an **operation**. Clients and agents send intents. The server checks permissions and validity, assigns the next sequence number, stores the operation, updates the map snapshot and broadcasts the result.

- The operation engine is the only component that changes map state.
- The operation and the snapshot are written together in one Cosmos DB transactional batch within the `mapId` partition.
- Edits to the same field are last-writer-wins. Structural conflicts, such as moving a deleted node, are rejected and the client resyncs.
- Agent writes are operations with status `Proposed`. An autopilot run may accept low-risk ones if its acceptance policy allows it. Updates to the Outcome take effect directly, because it is a live summary and not part of the map itself.
- The log stores what each operation changed, before and after. Undo uses this and works per field.

We don't use CRDTs.

## Reasons

- With so few writers, one ordered log is simpler than CRDTs.
- Undo, history, replay, the audit trail and agent suggestions all follow from the log.
- The backend stays entirely in .NET.
- Azure Fluid Relay, the managed service for the Fluid option, is being retired in February 2027.

## Consequences

- Editing needs a connection to the server. Offline editing isn't supported.
- Clients apply changes optimistically and must handle confirmation, rollback, and resync when they see a gap in sequence numbers.
- All operations on one map go through a single ordering point. That suits 1–4 people; much larger groups would need a new decision.
- The log keeps growing. Retention is an open question (README section 20).
- Every operation type needs validation rules, an inverse for undo, and unit tests.
