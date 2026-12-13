using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>A map of Alice in a tenant of its own, with the real engine and repositories.</summary>
internal sealed class TestMap
{
    public const string Root = "root";

    public static readonly Actor Alice = new(ActorKind.Human, "alice", "Alice");
    public static readonly Actor Bob = new(ActorKind.Human, "bob", "Bob");
    public static readonly Actor Explorer = new(ActorKind.Agent, "explorer", "Explorer");

    // Cosmos DB keeps the full precision of a timestamp, but a round one is easier to read in a failure.
    private static readonly DateTimeOffset Created = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private TestMap(CosmosFixture cosmos, string tenantId, string mapId)
    {
        TenantId = tenantId;
        MapId = mapId;
        Map = new Map(
            mapId, tenantId, $"Map of {tenantId}", "Goal", OutcomeType.Plan, Phase.Seed, Alice.Id,
            [new MapMember(Alice.Id, "Alice", MapRole.Owner), new MapMember(Bob.Id, "Bob", MapRole.Editor)],
            MapService.DefaultSettings, 0, Created, Created);
        Engine = new OperationEngine(
            new MapAuthorization(cosmos.Maps), cosmos.Maps, cosmos.Operations, cosmos.Runs, TimeProvider.System);
    }

    public string TenantId { get; }

    public string MapId { get; }

    public Map Map { get; }

    public OperationEngine Engine { get; }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static string NewTenant() => $"tenant-{Guid.NewGuid():N}";

    public static async Task<TestMap> CreateAsync(
        CosmosFixture cosmos, string? tenantId = null, string mapId = "map")
    {
        var map = new TestMap(cosmos, tenantId ?? NewTenant(), mapId);
        await cosmos.Maps.CreateAsync(
            map.TenantId, map.Map,
            MapState.Create(map.TenantId, mapId, Root, map.Map.Title, Alice, Created), Cancel);
        return map;
    }

    public Task<SubmitResult> SubmitAsync(Actor actor, OperationPayload payload, string? clientOpId = null) =>
        Engine.SubmitAsync(new OperationIntent(TenantId, MapId, actor, clientOpId, 0, payload), Cancel);

    public async Task<Operation> AppliedAsync(Actor actor, OperationPayload payload, string? clientOpId = null) =>
        (await SubmitAsync(actor, payload, clientOpId)).ShouldBeOfType<SubmitResult.Applied>().Operation.Operation;
}
