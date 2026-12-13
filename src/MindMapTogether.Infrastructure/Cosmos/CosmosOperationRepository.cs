using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed partial class CosmosOperationRepository(
    CosmosContainers containers, ILogger<CosmosOperationRepository> logger) : IOperationRepository
{
    /// <summary>
    /// Saves the operation, the changed parts of the snapshot and its header in one transactional
    /// batch. They are all in one container and one partition, which such a batch requires.
    /// </summary>
    public async Task<AppendResult> TryAppendAsync(
        string tenantId, AppliedOperation operation, MapState newState, CancellationToken cancellationToken)
    {
        var entry = operation.Operation;
        if (entry.TenantId != tenantId || newState.TenantId != tenantId
            || newState.MapId != entry.MapId || newState.Version != entry.Seq)
        {
            throw new ArgumentException(
                "The operation and the state must belong together and to this tenant.", nameof(operation));
        }

        var key = CosmosContainers.MapKey(tenantId, entry.MapId);
        var header = await containers.MapContent.FindAsync<SnapshotHeaderDocument>(
            SnapshotHeaderDocument.DocumentId, key, cancellationToken);
        if (header is null || header.Resource.Version != entry.Seq - 1)
        {
            return AppendResult.Conflict;
        }

        var changedParts = SnapshotParts.ChangedBy(operation.Changes);
        var partVersions = header.Resource.PartVersions.ToDictionary();
        foreach (var number in changedParts)
        {
            partVersions[number] = newState.Version;
        }

        var batch = containers.MapContent.CreateTransactionalBatch(key)
            .CreateItem(new OperationDocument(
                OperationDocument.DocumentId(entry.Seq), tenantId, entry.MapId, OperationDocument.TypeName,
                entry.Seq, entry.Id, entry.ClientOpId, entry.Actor.Kind, entry.Actor.Id, operation))
            .ReplaceItem(
                SnapshotHeaderDocument.DocumentId,
                SnapshotParts.CreateHeader(newState, partVersions),
                new TransactionalBatchItemRequestOptions { IfMatchEtag = header.ETag });
        foreach (var part in SnapshotParts.Create(newState, changedParts))
        {
            batch.UpsertItem(part);
        }

        var result = await ExecuteAsync(batch, cancellationToken);
        if (result == AppendResult.Saved)
        {
            await UpdateMapCopyAsync(tenantId, newState, entry.Timestamp, cancellationToken);
        }

        return result;
    }

    public async Task<AppliedOperation?> FindAsync(
        string tenantId, string mapId, string operationId, CancellationToken cancellationToken)
    {
        var query = Operations(tenantId, mapId, "AND c.operationId = @operationId")
            .WithParameter("@operationId", operationId);
        return (await QueryAsync(tenantId, mapId, query, cancellationToken)).SingleOrDefault();
    }

    public async Task<AppliedOperation?> FindByClientOpIdAsync(
        string tenantId, string mapId, Actor actor, string clientOpId, CancellationToken cancellationToken)
    {
        var query = Operations(
                tenantId, mapId, "AND c.clientOpId = @clientOpId AND c.actorKind = @kind AND c.actorId = @actorId")
            .WithParameter("@clientOpId", clientOpId)
            .WithParameter("@kind", actor.Kind.ToString())
            .WithParameter("@actorId", actor.Id);
        return (await QueryAsync(tenantId, mapId, query, cancellationToken)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<AppliedOperation>> GetSinceAsync(
        string tenantId, string mapId, long version, int maxCount, CancellationToken cancellationToken)
    {
        var query = Operations(tenantId, mapId, "AND c.seq > @version ORDER BY c.seq OFFSET 0 LIMIT @maxCount")
            .WithParameter("@version", version)
            .WithParameter("@maxCount", maxCount);
        return await QueryAsync(tenantId, mapId, query, cancellationToken);
    }

    /// <param name="condition">Fixed text only; values go in parameters.</param>
    private static QueryDefinition Operations(string tenantId, string mapId, string condition) =>
        new QueryDefinition(
            "SELECT VALUE c.entry FROM c "
            + $"WHERE c.tenantId = @tenantId AND c.mapId = @mapId AND c.type = @type {condition}")
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@mapId", mapId)
            .WithParameter("@type", OperationDocument.TypeName);

    private Task<List<AppliedOperation>> QueryAsync(
        string tenantId, string mapId, QueryDefinition query, CancellationToken cancellationToken) =>
        containers.MapContent.QueryAsync<AppliedOperation>(
            CosmosContainers.MapKey(tenantId, mapId), query, cancellationToken);

    private static async Task<AppendResult> ExecuteAsync(TransactionalBatch batch, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await batch.ExecuteAsync(cancellationToken);
            return response.StatusCode switch
            {
                _ when response.IsSuccessStatusCode => AppendResult.Saved,

                // The sequence number is taken, or the header has changed since we read it.
                HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed => AppendResult.Conflict,
                HttpStatusCode.RequestEntityTooLarge => AppendResult.TooLarge,

                // Anything else, such as throttling that outlasts the retries of the SDK, is an error.
                _ => throw response.ToException(),
            };
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.RequestEntityTooLarge)
        {
            return AppendResult.TooLarge;
        }
    }

    /// <summary>
    /// Copies version and phase to the map, for lists. The operation is already saved, so a failure
    /// here must not look like a failed operation; the next operation corrects the copy.
    /// </summary>
    private async Task UpdateMapCopyAsync(
        string tenantId, MapState state, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        try
        {
            await containers.Maps.PatchItemAsync<MapDocument>(
                state.MapId,
                CosmosContainers.TenantKey(tenantId),
                [
                    PatchOperation.Set("/map/version", state.Version),
                    PatchOperation.Set("/map/phase", state.Phase),
                    PatchOperation.Set("/map/updatedAt", updatedAt),
                ],
                new PatchItemRequestOptions
                {
                    FilterPredicate = $"FROM c WHERE c.map.version < {state.Version}",
                    EnableContentResponseOnWrite = false,
                },
                cancellationToken);
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            // A later operation got here first.
        }
        catch (Exception exception) when (exception is CosmosException or OperationCanceledException)
        {
            LogCopyFailed(logger, state.Version, state.MapId, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not copy version {Version} to map {MapId}.")]
    private static partial void LogCopyFailed(ILogger logger, long version, string mapId, Exception exception);
}
