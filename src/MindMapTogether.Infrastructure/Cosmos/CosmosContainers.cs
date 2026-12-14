using Microsoft.Azure.Cosmos;

namespace MindMapTogether.Infrastructure.Cosmos;

/// <summary>
/// The containers of README section 13. They are created by the AppHost (locally) and by Bicep (in
/// Azure), because the API's identity may only read and write data. Keep the three in step.
/// </summary>
internal sealed class CosmosContainers(CosmosClient client, CosmosOptions options)
{
    public const string MapsName = "maps";
    public const string MapContentName = "mapcontent";
    public const string RunsName = "runs";
    public const string UsageName = "usage";

    /// <summary>Partition key /tenantId.</summary>
    public Container Maps => client.GetContainer(options.Database, MapsName);

    /// <summary>Partition key /tenantId, /mapId.</summary>
    public Container MapContent => client.GetContainer(options.Database, MapContentName);

    /// <summary>Partition key /tenantId, /mapId.</summary>
    public Container Runs => client.GetContainer(options.Database, RunsName);

    /// <summary>Partition key /tenantId.</summary>
    public Container Usage => client.GetContainer(options.Database, UsageName);

    public static PartitionKey TenantKey(string tenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        return new PartitionKey(tenantId);
    }

    /// <summary>
    /// The key of one map. It starts with the tenant, so there is no way to reach the content of a
    /// map without saying which tenant it belongs to.
    /// </summary>
    public static PartitionKey MapKey(string tenantId, string mapId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        return new PartitionKeyBuilder().Add(tenantId).Add(mapId).Build();
    }

    /// <summary>
    /// Whether a value sent by a client can be the id of a document. Cosmos DB refuses other values
    /// with an error, while for the caller such a document simply does not exist.
    /// </summary>
    public static bool IsValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 200 && id.IndexOfAny(['/', '\\', '?', '#']) < 0;
}
