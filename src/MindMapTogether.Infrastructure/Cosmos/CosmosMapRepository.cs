using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using MindMapTogether.Application;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosMapRepository(CosmosContainers containers) : IMapRepository
{
    private const int MaxReadAttempts = 10;

    private readonly JsonSerializerOptions _jsonOptions = MapJson.CreateOptions();

    public async Task<Map?> GetAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        if (!CosmosContainers.IsValidId(mapId))
        {
            return null;
        }

        var response = await containers.Maps.FindAsync<MapDocument>(
            mapId, CosmosContainers.TenantKey(tenantId), cancellationToken);
        return response?.Resource is { DeletedAt: null } document ? document.Map : null;
    }

    public async Task<IReadOnlyList<Map>> ListForMemberAsync(
        string tenantId, string userId, CancellationToken cancellationToken)
    {
        var query = new QueryDefinition(
            """
            SELECT VALUE c.map FROM c
            WHERE c.tenantId = @tenantId
            AND (NOT IS_DEFINED(c.deletedAt) OR IS_NULL(c.deletedAt))
            AND ARRAY_CONTAINS(c.map.members, { "userId": @userId }, true)
            """)
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@userId", userId);

        var maps = await containers.Maps.QueryAsync<Map>(
            CosmosContainers.TenantKey(tenantId), query, cancellationToken);
        return [.. maps.OrderByDescending(map => map.UpdatedAt)];
    }

    public async Task<MapState?> GetStateAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        if (!CosmosContainers.IsValidId(mapId))
        {
            return null;
        }

        for (var attempt = 0; attempt < MaxReadAttempts; attempt++)
        {
            var (header, parts) = await ReadSnapshotAsync(tenantId, mapId, cancellationToken);
            if (header is null)
            {
                return null;
            }

            if (SnapshotParts.Combine(header, parts) is { } state)
            {
                return state;
            }
        }

        throw new InvalidOperationException($"Could not read a consistent snapshot of map '{mapId}'.");
    }

    public async Task CreateAsync(string tenantId, Map map, MapState state, CancellationToken cancellationToken)
    {
        if (map.TenantId != tenantId || state.TenantId != tenantId || state.MapId != map.Id)
        {
            throw new ArgumentException("The map and its state must belong together and to this tenant.", nameof(map));
        }

        var numbers = SnapshotParts.UsedBy(state);
        var batch = containers.MapContent
            .CreateTransactionalBatch(CosmosContainers.MapKey(tenantId, map.Id))
            .CreateItem(SnapshotParts.CreateHeader(state, numbers.ToDictionary(number => number, _ => state.Version)));
        foreach (var part in SnapshotParts.Create(state, numbers))
        {
            batch.CreateItem(part);
        }

        using (var response = await batch.ExecuteAsync(cancellationToken))
        {
            if (!response.IsSuccessStatusCode)
            {
                throw response.ToException();
            }
        }

        // The map comes last: without it nobody can reach the content, so a failure halfway leaves
        // nothing that anybody can see.
        await containers.Maps.CreateItemAsync(
            new MapDocument(map.Id, tenantId, map),
            CosmosContainers.TenantKey(tenantId),
            cancellationToken: cancellationToken);
    }

    public Task<Map?> UpdateAsync(
        string tenantId, string mapId, MapUpdate update, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        // Only the given fields, so that this never undoes a version or phase that is saved meanwhile.
        var changes = new List<PatchOperation> { PatchOperation.Set("/map/updatedAt", updatedAt) };
        if (update.Title is not null)
        {
            changes.Add(PatchOperation.Set("/map/title", update.Title));
        }

        if (update.Goal is not null)
        {
            changes.Add(PatchOperation.Set("/map/goal", update.Goal));
        }

        if (update.OutcomeType is { } outcomeType)
        {
            changes.Add(PatchOperation.Set("/map/outcomeType", outcomeType));
        }

        if (update.Settings is not null)
        {
            changes.Add(PatchOperation.Set("/map/settings", update.Settings));
        }

        if (update.WebResearchEnabled is { } isEnabled)
        {
            changes.Add(PatchOperation.Set("/map/settings/webResearchEnabled", isEnabled));
        }

        if (update.RunBudget is { } runBudget)
        {
            changes.Add(PatchOperation.Set("/map/settings/runBudget", runBudget));
        }

        if (update.MapBudget is { } mapBudget)
        {
            changes.Add(PatchOperation.Set("/map/settings/mapBudget", mapBudget));
        }

        if (update.Layout is { } layout)
        {
            changes.Add(PatchOperation.Set("/map/settings/layout", layout));
        }

        if (update.SuggestRelations is { } suggest)
        {
            changes.Add(PatchOperation.Set("/map/settings/suggestRelations", suggest));
        }

        if (update.Reach is { } reach)
        {
            changes.Add(PatchOperation.Set("/map/settings/reach", reach));
        }

        if (update.Brief is { } brief)
        {
            changes.Add(PatchOperation.Set("/map/settings/brief", brief));
        }

        if (update.AgentModels is { } models)
        {
            changes.Add(PatchOperation.Set("/map/settings/agentModels", models));
        }

        return PatchAsync(tenantId, mapId, changes, cancellationToken);
    }

    public async Task<bool> DeleteAsync(
        string tenantId, string mapId, DateTimeOffset deletedAt, CancellationToken cancellationToken) =>
        await PatchAsync(tenantId, mapId, [PatchOperation.Set("/deletedAt", deletedAt)], cancellationToken) is not null;

    public async Task<IReadOnlyList<DeletedMap>> ListDeletedAsync(
        string tenantId, string ownerId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var query = new QueryDefinition(
            """
            SELECT * FROM c
            WHERE c.tenantId = @tenantId
            AND IS_DEFINED(c.deletedAt) AND NOT IS_NULL(c.deletedAt)
            AND c.map.ownerId = @ownerId
            """)
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@ownerId", ownerId);

        // An owner deletes few maps, so the date is compared here rather than as text in the query.
        var documents = await containers.Maps.QueryAsync<MapDocument>(
            CosmosContainers.TenantKey(tenantId), query, cancellationToken);
        return [.. documents
            .Where(document => document.DeletedAt >= since)
            .Select(document => new DeletedMap(document.Map, document.DeletedAt!.Value))
            .OrderByDescending(deleted => deleted.DeletedAt)];
    }

    public Task<Map?> RestoreAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        PatchAsync(
            tenantId, mapId, [PatchOperation.Remove("/deletedAt")], cancellationToken,
            onlyIf: "FROM c WHERE IS_DEFINED(c.deletedAt) AND NOT IS_NULL(c.deletedAt)");

    /// <summary>Returns the changed map, or null when it does not exist or has been deleted.</summary>
    private async Task<Map?> PatchAsync(
        string tenantId, string mapId, IReadOnlyList<PatchOperation> changes, CancellationToken cancellationToken,
        string onlyIf = "FROM c WHERE NOT IS_DEFINED(c.deletedAt) OR IS_NULL(c.deletedAt)")
    {
        if (!CosmosContainers.IsValidId(mapId))
        {
            return null;
        }

        try
        {
            var response = await containers.Maps.PatchItemAsync<MapDocument>(
                mapId,
                CosmosContainers.TenantKey(tenantId),
                changes,
                new PatchItemRequestOptions
                {
                    FilterPredicate = onlyIf,
                },
                cancellationToken);
            return response.Resource.Map;
        }
        catch (CosmosException exception)
            when (exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.PreconditionFailed)
        {
            return null;
        }
    }

    private async Task<(SnapshotHeaderDocument? Header, List<SnapshotPartDocument> Parts)> ReadSnapshotAsync(
        string tenantId, string mapId, CancellationToken cancellationToken)
    {
        var query = new QueryDefinition(
            "SELECT * FROM c WHERE c.tenantId = @tenantId AND c.mapId = @mapId AND c.type IN (@header, @part)")
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@mapId", mapId)
            .WithParameter("@header", SnapshotHeaderDocument.TypeName)
            .WithParameter("@part", SnapshotPartDocument.TypeName);

        SnapshotHeaderDocument? header = null;
        var parts = new List<SnapshotPartDocument>();
        foreach (var document in await containers.MapContent.QueryAsync<JsonElement>(
            CosmosContainers.MapKey(tenantId, mapId), query, cancellationToken))
        {
            if (document.GetProperty("type").GetString() == SnapshotHeaderDocument.TypeName)
            {
                header = document.Deserialize<SnapshotHeaderDocument>(_jsonOptions);
            }
            else
            {
                parts.Add(document.Deserialize<SnapshotPartDocument>(_jsonOptions)!);
            }
        }

        return (header, parts);
    }
}
