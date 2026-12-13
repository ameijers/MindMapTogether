# ADR 0003: How a map is stored in Cosmos DB

- **Status:** accepted
- **Source:** README sections 13 and 14; builds on [ADR 0001](0001-server-authoritative-operation-log.md)

## Context

Saving an operation must do two things or neither: add the operation to the log, and update the snapshot of the map. Data of one tenant must never reach another. Maps can grow to hundreds of nodes with long texts, and every small edit is saved.

Three properties of Cosmos DB decide how this can be done:

- A transactional batch works only within one container and one partition key.
- A document can be at most 2 MB, and so can a whole batch.
- Writing a document costs the same for a small change as for a full rewrite, and the partition key of a container can't be changed later.

The first version of the README had the operation log in its own container, `/mapId` as partition key, and the snapshot as one document.

## Decision

**1. The operation log is in `mapcontent`, next to the snapshot.** There is no `operations` container. One batch creates the operation, replaces the header of the snapshot and writes what changed.

**2. `mapcontent` and `runs` have the hierarchical partition key `/tenantId`, `/mapId`.** `maps` and `usage` keep `/tenantId`.

**3. The snapshot is split over several documents.** A header holds the version, phase, Outcome and the version of each part. Up to 32 parts hold the nodes, edges and proposed changes. The part of an item follows from a hash of its id. An operation writes only the header and the parts it touches.

Two checks keep writers apart. The header is replaced only if its ETag is unchanged, and the id of an operation contains its sequence number, so a number can be used only once. If either check fails, nothing is saved and the engine tries again with the new state.

## Reasons

- A shared container is the only way to save the operation and the snapshot together.
- With the tenant in the partition key, the content of a map can't be read without naming the tenant, even by a query that forgets its filter.
- One snapshot document would reach the 2 MB limit on large maps, and the cost of each edit would grow with the size of the map.

## Alternatives considered

- **Separate containers, with the snapshot built from the log by a background process:** the snapshot lags behind, and the server needs it up to date to validate the next operation.
- **One document per node:** the cheapest writes, but opening a map reads hundreds of documents, and deleting a large branch exceeds the limit of 100 operations per batch.
- **A combined key such as `tenantId|mapId` in one property:** works too, but puts the burden on our own code instead of on the database.

## Consequences

- Reading a snapshot takes one query for several documents. If somebody saves in between, the versions of the parts don't match the header and the map is read again.
- The number of parts (32) and the hash are part of the storage format. Changing them needs a migration.
- An operation that changes more than fits in one batch is rejected with `OperationTooLarge`. In practice only a delete or merge of a very large branch can get there.
- Phase, version and update time on the `maps` document are copies for the list of maps. They are written just after the operation; if that fails, the snapshot is right and the copy catches up with the next operation.
- The containers are defined three times: in the AppHost for local use, in Bicep for Azure, and by name in `CosmosContainers.cs`. They must be kept in step.
