using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using MindMapTogether.Domain.Usage;
using MindMapTogether.Infrastructure.Cosmos;
using static MindMapTogether.Infrastructure.Tests.TestMap;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>
/// Proves that one tenant cannot reach data of another, for every method of every repository. The
/// other tenant knows all ids and even has a person with the same user id.
/// </summary>
public sealed class TenantIsolationTests(CosmosFixture cosmos)
{
    private static readonly Type[] Repositories =
    [
        typeof(IMapRepository), typeof(IOperationRepository), typeof(IChatRepository), typeof(IRunRepository),
        typeof(IUsageRepository), typeof(IDocumentRepository),
    ];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void Every_repository_method_asks_for_the_tenant_first()
    {
        var all = typeof(AssemblyMarker).Assembly.GetTypes()
            .Where(type => type.Name.EndsWith("Repository", StringComparison.Ordinal))
            .SelectMany(type => type.GetInterfaces())
            .Distinct();
        all.ShouldBe(Repositories, ignoreOrder: true, "Add new repositories to these tests.");

        // The content of documents and the search are no repositories, but the same rule applies.
        foreach (var method in Repositories.Append(typeof(IDocumentStore)).Append(typeof(IKnowledgeService))
            .SelectMany(type => type.GetMethods()).Where(method => !method.IsSpecialName))
        {
            var first = method.GetParameters()[0];
            first.Name.ShouldBe("tenantId", $"{method.DeclaringType!.Name}.{method.Name}");
            first.ParameterType.ShouldBe(typeof(string));
        }
    }

    [Fact]
    public async Task Maps_of_another_tenant_cannot_be_read_listed_changed_or_deleted()
    {
        var map = await CreateAsync(cosmos);
        var intruder = NewTenant();

        (await cosmos.Maps.GetAsync(intruder, map.MapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.GetStateAsync(intruder, map.MapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.ListForMemberAsync(intruder, Alice.Id, Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.UpdateAsync(intruder, map.MapId, new MapUpdate("Stolen"), DateTimeOffset.UtcNow, Cancel))
            .ShouldBeNull();
        (await cosmos.Maps.DeleteAsync(intruder, map.MapId, DateTimeOffset.UtcNow, Cancel)).ShouldBeFalse();

        (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldHaveContentOf(map.Map);
    }

    [Fact]
    public async Task Deleted_maps_of_another_tenant_cannot_be_listed_or_restored()
    {
        var map = await CreateAsync(cosmos);
        var intruder = NewTenant();
        var deletedAt = DateTimeOffset.UtcNow;
        await cosmos.Maps.DeleteAsync(map.TenantId, map.MapId, deletedAt, Cancel);

        (await cosmos.Maps.ListDeletedAsync(intruder, Alice.Id, deletedAt.AddDays(-1), Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.RestoreAsync(intruder, map.MapId, Cancel)).ShouldBeNull();

        (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.ListDeletedAsync(map.TenantId, Alice.Id, deletedAt.AddDays(-1), Cancel))
            .ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Operations_of_another_tenant_cannot_be_read_or_added()
    {
        var map = await CreateAsync(cosmos);
        var operation = await map.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"), "c1");
        var intruder = NewTenant();

        (await cosmos.Operations.FindAsync(intruder, map.MapId, operation.Id, Cancel)).ShouldBeNull();
        (await cosmos.Operations.FindByClientOpIdAsync(intruder, map.MapId, Alice, "c1", Cancel)).ShouldBeNull();
        (await cosmos.Operations.GetSinceAsync(intruder, map.MapId, 0, 100, Cancel)).ShouldBeEmpty();

        var state = (await cosmos.Maps.GetStateAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();
        var (entry, next) = Prepare(state, new AddNodePayload("b", Root, "B"));

        // Claiming to be another tenant than the one in the operation is a bug in the caller.
        await Should.ThrowAsync<ArgumentException>(
            () => cosmos.Operations.TryAppendAsync(intruder, entry, next, Cancel));

        // With a consistent but wrong tenant there is no such map.
        var forged = entry with { Operation = entry.Operation with { TenantId = intruder } };
        (await cosmos.Operations.TryAppendAsync(intruder, forged, next with { TenantId = intruder }, Cancel))
            .ShouldBe(AppendResult.Conflict);

        (await cosmos.Maps.GetStateAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull().Version.ShouldBe(1);
    }

    [Fact]
    public async Task Messages_of_another_tenant_cannot_be_read_or_replaced()
    {
        var map = await CreateAsync(cosmos);
        var message = Message(map.TenantId, "Secret");
        await cosmos.Chat.AddAsync(map.TenantId, message, Cancel);
        var intruder = NewTenant();

        (await cosmos.Chat.GetLatestAsync(intruder, map.MapId, null, 100, Cancel)).ShouldBeEmpty();
        await Should.ThrowAsync<ArgumentException>(() => cosmos.Chat.AddAsync(intruder, message, Cancel));

        // The same author and client id in another tenant is another message, and reveals nothing.
        var own = await cosmos.Chat.AddAsync(intruder, Message(intruder, "Mine"), Cancel);
        own.Content.ShouldBe("Mine");
        (await cosmos.Chat.GetLatestAsync(map.TenantId, map.MapId, null, 100, Cancel))
            .ShouldHaveSingleItem().Content.ShouldBe("Secret");
    }

    [Fact]
    public async Task Runs_of_another_tenant_cannot_be_read_or_changed()
    {
        var tenantId = NewTenant();
        var run = new AgentRun(
            "run-1", tenantId, "map", RunMode.Autopilot, 3, 0, 1m, 0.25m, AcceptancePolicy.AutoAcceptLowRisk, null,
            RunStatus.Running, Alice.Id, DateTimeOffset.UnixEpoch, null);
        await cosmos.Runs.SaveAsync(tenantId, run, Cancel);

        (await cosmos.Runs.GetAsync(tenantId, "map", "run-1", Cancel)).ShouldBe(run);
        (await cosmos.Runs.GetAsync(NewTenant(), "map", "run-1", Cancel)).ShouldBeNull();
        (await cosmos.Runs.GetAsync(tenantId, "other-map", "run-1", Cancel)).ShouldBeNull();

        // Claiming to be another tenant than the one in the run is a bug in the caller.
        var intruder = NewTenant();
        await Should.ThrowAsync<ArgumentException>(() => cosmos.Runs.SaveAsync(intruder, run, Cancel));

        // The same id in another tenant is another run.
        await cosmos.Runs.SaveAsync(intruder, run with { TenantId = intruder, Status = RunStatus.Stopped }, Cancel);
        (await cosmos.Runs.GetAsync(tenantId, "map", "run-1", Cancel)).ShouldBe(run);

        await cosmos.Runs.SaveAsync(tenantId, run with { Status = RunStatus.Completed }, Cancel);
        (await cosmos.Runs.GetAsync(tenantId, "map", "run-1", Cancel))
            .ShouldNotBeNull().Status.ShouldBe(RunStatus.Completed);
    }

    [Fact]
    public async Task Usage_is_stored_with_its_own_tenant_only()
    {
        var tenantId = NewTenant();
        var intruder = NewTenant();
        var record = new UsageRecord(
            "usage-1", tenantId, "map", "run-1", Alice.Id, Explorer.Id, "fast-model", 100, 40, 20, 5, null, null,
            DateTimeOffset.UnixEpoch, Searches: 2);

        await cosmos.Usage.AddAsync(tenantId, record, Cancel);
        await Should.ThrowAsync<ArgumentException>(() => cosmos.Usage.AddAsync(intruder, record, Cancel));

        var stored = await cosmos.Containers.Usage.FindAsync<UsageDocument>(
            "usage-1", CosmosContainers.TenantKey(tenantId), Cancel);
        stored.ShouldNotBeNull().Resource.Usage.ShouldBe(record);
        (await cosmos.Containers.Usage.FindAsync<UsageDocument>(
            "usage-1", CosmosContainers.TenantKey(intruder), Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Costs_are_added_up_within_one_tenant()
    {
        var tenantId = NewTenant();
        var intruder = NewTenant();
        var may = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero);
        await AddAsync(tenantId, "1", "map", Alice.Id, may, cost: 0.25m);
        await AddAsync(tenantId, "2", "map", Bob.Id, may.AddDays(3), cost: 0.5m);
        await AddAsync(tenantId, "3", "map", Alice.Id, may.AddMonths(1).AddMilliseconds(-1), cost: null);
        await AddAsync(tenantId, "4", "other-map", Alice.Id, may.AddHours(5), cost: 0.125m);
        await AddAsync(tenantId, "5", "map", Alice.Id, may.AddMonths(1), cost: null, agent: "critic");
        await AddAsync(intruder, "1", "map", Alice.Id, may, cost: 8m);

        var map = await cosmos.Usage.SumForMapAsync(tenantId, "map", Cancel);
        map.OrderBy(sum => sum.Agent).ShouldBe(
        [
            new UsageSum("critic", "fast-model", 0, new UsageAmounts(100, 40, 30, 20, 0, 2, 1)),
            new UsageSum("explorer", "fast-model", 0.75m, new UsageAmounts(100, 40, 30, 20, 0, 2, 1)),
        ]);

        // A month starts at its first moment, and ends just before the next one.
        (await cosmos.Usage.SumForUserAsync(tenantId, Alice.Id, may, may.AddMonths(1), Cancel)).ShouldBe(
            [new UsageSum("explorer", "fast-model", 0.375m, new UsageAmounts(100, 40, 30, 20, 0, 2, 1))]);

        (await cosmos.Usage.SumForMapAsync(intruder, "map", Cancel)).ShouldHaveSingleItem().Cost.ShouldBe(8m);
        (await cosmos.Usage.SumForUserAsync(intruder, Alice.Id, may, may.AddMonths(1), Cancel))
            .ShouldHaveSingleItem().Cost.ShouldBe(8m);
        (await cosmos.Usage.SumForMapAsync(NewTenant(), "map", Cancel)).ShouldBeEmpty();
        (await cosmos.Usage.SumForUserAsync(NewTenant(), Alice.Id, may, may.AddMonths(1), Cancel)).ShouldBeEmpty();

        Task AddAsync(
            string tenant, string id, string mapId, string userId, DateTimeOffset at, decimal? cost,
            string agent = "explorer") =>
            cosmos.Usage.AddAsync(
                tenant,
                new UsageRecord(
                    id, tenant, mapId, "run", userId, agent, "fast-model", 100, 40, 20, 5, cost,
                    cost is null ? null : "EUR", at, Searches: 2, CacheWriteTokens: 30, DocumentSearches: 1),
                Cancel);
    }

    [Fact]
    public async Task Latest_runs_of_one_kind_are_listed_within_one_map_and_tenant()
    {
        var tenantId = NewTenant();
        var intruder = NewTenant();
        await SaveAsync(tenantId, "map", "run-1", RunMode.Autopilot);
        await SaveAsync(tenantId, "map", "run-2", RunMode.Interactive);
        await SaveAsync(tenantId, "map", "run-3", RunMode.Autopilot);
        await SaveAsync(tenantId, "map", "run-4", RunMode.Autopilot);
        await SaveAsync(tenantId, "other-map", "run-5", RunMode.Autopilot);
        await SaveAsync(intruder, "map", "run-6", RunMode.Autopilot);

        (await ListAsync(tenantId, 2)).ShouldBe(["run-4", "run-3"]);
        (await ListAsync(tenantId, 10)).ShouldBe(["run-4", "run-3", "run-1"]);
        (await ListAsync(intruder, 10)).ShouldBe(["run-6"]);
        (await ListAsync(NewTenant(), 10)).ShouldBeEmpty();

        var details = (await cosmos.Runs.GetAsync(tenantId, "map", "run-1", Cancel)).ShouldNotBeNull();
        details.Rounds.ShouldNotBeNull().ShouldHaveSingleItem().Turns.ShouldBe([new RunTurn("critic", "Text", 2, 0.01m)]);
        (details.EndReason, details.Counts).ShouldBe((RunEndReason.Enough, new RunCounts(1, 1, 0, 0)));

        async Task<IEnumerable<string>> ListAsync(string tenant, int maxCount) =>
            (await cosmos.Runs.ListLatestAsync(tenant, "map", RunMode.Autopilot, maxCount, Cancel)).Select(run => run.Id);

        Task SaveAsync(string tenant, string mapId, string id, RunMode mode) => cosmos.Runs.SaveAsync(
            tenant,
            new AgentRun(
                id, tenant, mapId, mode, 3, 1, 1m, 0.25m, AcceptancePolicy.ReviewAtCheckpoint, null,
                RunStatus.Completed, Alice.Id, DateTimeOffset.UnixEpoch, null, "Goal", RunEndReason.Enough,
                [new RunRound(1, "Plan", [new RunTurn("critic", "Text", 2, 0.01m)])], new RunCounts(1, 1, 0, 0)),
            Cancel);
    }

    [Fact]
    public async Task Maps_with_the_same_id_in_two_tenants_stay_apart()
    {
        var ours = await CreateAsync(cosmos);
        var theirs = await CreateAsync(cosmos);

        await ours.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"), "c1");
        await theirs.AppliedAsync(Alice, new AddNodePayload("b", Root, "B"), "c1");

        (await cosmos.Maps.GetStateAsync(ours.TenantId, ours.MapId, Cancel)).ShouldNotBeNull()
            .Nodes.Keys.ShouldBe([Root, "a"], ignoreOrder: true);
        (await cosmos.Maps.GetStateAsync(theirs.TenantId, theirs.MapId, Cancel)).ShouldNotBeNull()
            .Nodes.Keys.ShouldBe([Root, "b"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Key_cannot_be_made_without_a_tenant(string? tenantId)
    {
        Should.Throw<ArgumentException>(() => CosmosContainers.TenantKey(tenantId!));
        Should.Throw<ArgumentException>(() => CosmosContainers.MapKey(tenantId!, "map"));
    }

    private static ChatMessage Message(string tenantId, string content) => new(
        Guid.CreateVersion7().ToString(), tenantId, "map", Alice, MessageKind.Message, content, [], [], null, "c1",
        DateTimeOffset.UnixEpoch);

    private static (AppliedOperation Entry, MapState Next) Prepare(MapState state, OperationPayload payload)
    {
        var operation = new Operation(
            Guid.NewGuid().ToString(), state.TenantId, state.MapId, state.Version + 1, Alice, payload,
            SuggestionStatus.Accepted, null, null, DateTimeOffset.UnixEpoch);
        var applied = state.Apply(operation).ShouldBeOfType<OperationResult.Applied>();
        return (new AppliedOperation(operation, applied.Changes), applied.State);
    }
}
