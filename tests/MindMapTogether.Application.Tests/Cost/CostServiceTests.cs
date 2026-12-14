using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Tests.Cost;

/// <summary>What something costs, and when a budget is used up.</summary>
public sealed class CostServiceTests
{
    private const string Tenant = "tenant-1";
    private const string MapId = "map";

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TestUser Alice = new("alice");
    private static readonly TestUser Bob = new("bob");

    private readonly InMemoryMapStore _store = new();
    private readonly CostService _costs;

    public CostServiceTests()
    {
        AddMap(Alice, MapId, (Alice, MapRole.Owner), (Bob, MapRole.Viewer));
        _costs = Create();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static CostOptions Prices => new()
    {
        UserMonthBudget = 5m,
        InternetSearches = 10m,
        DocumentSearches = 1m,
        Prices =
        {
            ["model"] = new ServicePrice { Input = 100m, CachedInput = 10m, CacheWrite = 125m, Output = 500m },
            ["reader"] = new ServicePrice { Pages = 4m },
        },
    };

    [Fact]
    public async Task Tokens_are_charged_by_what_happened_to_them()
    {
        var cost = await _costs.RecordAsync(Tenant, Tokens(input: 10_000, cached: 3_000, written: 6_000, output: 1_000));

        // 1,000 x 100 + 3,000 x 10 + 6,000 x 125 + 1,000 x 500, per million.
        cost.ShouldBe(1.38m);
        var record = _store.Usage.ShouldHaveSingleItem();
        (record.EstimatedCost, record.Currency).ShouldBe((1.38m, "EUR"));
    }

    [Fact]
    public async Task Pages_and_searches_are_charged_per_thousand()
    {
        (await _costs.RecordAsync(Tenant, Record("reader") with { Pages = 500 })).ShouldBe(2m);
        (await _costs.RecordAsync(Tenant, Record("model") with { Searches = 3 })).ShouldBe(0.03m);
        (await _costs.RecordAsync(Tenant, Record("search_documents") with { DocumentSearches = 2 })).ShouldBe(0.002m);

        (await _costs.GetMapCostAsync(Tenant, MapId, Cancel)).ShouldBe(2.032m);
    }

    [Fact]
    public async Task What_has_no_price_is_stored_without_an_amount()
    {
        (await _costs.RecordAsync(Tenant, Tokens(1, 0, 0, 1) with { Deployment = "unknown" })).ShouldBe(0);

        var record = _store.Usage.ShouldHaveSingleItem();
        record.EstimatedCost.ShouldBeNull();
        record.Currency.ShouldBeNull();
    }

    [Fact]
    public async Task Earlier_usage_without_an_amount_gets_the_price_of_today()
    {
        await _store.AddAsync(Tenant, Tokens(10_000, 0, 0, 0), Cancel);
        await _store.AddAsync(Tenant, Record("reader") with { Pages = 250, EstimatedCost = 0.5m }, Cancel);

        (await Create().GetMapCostAsync(Tenant, MapId, Cancel)).ShouldBe(1.5m);
    }

    [Fact]
    public async Task Total_is_the_same_after_a_restart_also_when_everything_happens_at_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => _costs.RecordAsync(Tenant, Tokens(1_000, 0, 0, 0))));

        (await _costs.GetMapCostAsync(Tenant, MapId, Cancel)).ShouldBe(5m);
        (await Create().GetMapCostAsync(Tenant, MapId, Cancel)).ShouldBe(5m);
    }

    [Fact]
    public async Task Budget_of_the_map_counts_for_everybody_on_it()
    {
        var map = (await _store.GetAsync(Tenant, MapId, Cancel))!;
        map = map with { Settings = map.Settings with { MapBudget = 1m } };
        (await _costs.FindUsedUpAsync(map, "bob", Cancel)).ShouldBeNull();

        await _costs.RecordAsync(Tenant, Tokens(9_999, 0, 0, 0));
        (await _costs.FindUsedUpAsync(map, "bob", Cancel)).ShouldBeNull();

        await _costs.RecordAsync(Tenant, Tokens(1, 0, 0, 0));
        (await _costs.FindUsedUpAsync(map, "bob", Cancel)).ShouldBe(BudgetKind.Map);

        // The owner raises it.
        (await _costs.FindUsedUpAsync(
            map with { Settings = map.Settings with { MapBudget = 2m } }, "bob", Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Budget_of_a_person_counts_over_all_maps_in_this_month()
    {
        var map = (await _store.GetAsync(Tenant, MapId, Cancel))!;
        await _store.AddAsync(
            Tenant, Record("reader") with { EstimatedCost = 100m, Timestamp = Now.AddMonths(-1), MapId = "old" }, Cancel);
        await _store.AddAsync(
            "tenant-2", Record("reader") with { TenantId = "tenant-2", EstimatedCost = 100m }, Cancel);
        (await _costs.FindUsedUpAsync(map, "alice", Cancel)).ShouldBeNull();

        await _costs.RecordAsync(Tenant, Record("reader") with { MapId = "another-map", Pages = 1_250 });

        (await _costs.FindUsedUpAsync(map, "alice", Cancel)).ShouldBe(BudgetKind.Person);
        (await _costs.FindUsedUpAsync(map, "bob", Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Everybody_on_a_map_sees_its_cost_and_nobody_else()
    {
        await _costs.RecordAsync(Tenant, Tokens(10_000, 0, 0, 0));
        await _costs.RecordAsync(Tenant, Tokens(20_000, 0, 0, 0) with { Agent = "critic" });
        await _costs.RecordAsync(Tenant, Tokens(5_000, 0, 0, 0));
        await _costs.RecordAsync(Tenant, Tokens(10_000, 0, 0, 0) with { MapId = "another-map" });

        var overview = (await Overview().GetMapAsync(Bob, MapId, Cancel)).Value.ShouldNotBeNull();

        (overview.Total, overview.Budget, overview.Currency).ShouldBe((3.5m, 10m, "EUR"));
        overview.Items.ShouldBe([new CostItem("critic", "model", 2m), new CostItem("explorer", "model", 1.5m)]);
        (await Overview().GetMapAsync(new TestUser("stranger"), MapId, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await Overview().GetMapAsync(new TestUser("tenant-2", "alice", "Alice"), MapId, Cancel))
            .Status.ShouldBe(ServiceStatus.NotFound);
    }

    [Fact]
    public async Task People_only_see_their_own_total_of_this_month()
    {
        await _costs.RecordAsync(Tenant, Tokens(10_000, 0, 0, 0));
        await _costs.RecordAsync(Tenant, Tokens(20_000, 0, 0, 0) with { MapId = "another-map" });
        await _costs.RecordAsync(Tenant, Tokens(40_000, 0, 0, 0) with { UserId = "bob" });
        await _costs.RecordAsync(Tenant, Tokens(80_000, 0, 0, 0) with { Timestamp = Now.AddMonths(-1) });

        var mine = await Overview().GetMineAsync(Alice, Cancel);

        (mine.Total, mine.Budget).ShouldBe((3m, 5m));
        (await Overview().GetMineAsync(new TestUser("tenant-2", "alice", "Alice"), Cancel)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task Storage_that_fails_does_not_stop_the_agents()
    {
        var costs = new CostService(
            new BrokenUsage(), Options.Create(Prices), new FixedTime(), NullLogger<CostService>.Instance);

        (await costs.RecordAsync(Tenant, Tokens(10_000, 0, 0, 0))).ShouldBe(1m);

        // Without a total there is no way to know whether there is budget left.
        await Should.ThrowAsync<InvalidOperationException>(() => costs.GetMapCostAsync(Tenant, MapId, Cancel));
    }

    private static UsageRecord Record(string service) => new(
        Guid.NewGuid().ToString(), Tenant, MapId, "run", "alice", "explorer", service, 0, 0, 0, 0, null, null, Now);

    private static UsageRecord Tokens(long input, long cached, long written, long output) => Record("model") with
    {
        InputTokens = input,
        CachedInputTokens = cached,
        CacheWriteTokens = written,
        OutputTokens = output,
    };

    private CostService Create() =>
        new(_store, Options.Create(Prices), new FixedTime(), NullLogger<CostService>.Instance);

    private CostOverviewService Overview() => new(
        new MapAuthorization(_store), _store, _store, _costs, Options.Create(Prices), new FixedTime());

    private void AddMap(TestUser owner, string mapId, params (TestUser User, MapRole Role)[] members) => _store.Add(
        new Map(
            mapId, owner.TenantId, "Map", "", OutcomeType.Plan, Phase.Seed, owner.UserId,
            [.. members.Select(member => new MapMember(member.User.UserId, member.User.DisplayName, member.Role))],
            MapService.DefaultSettings, 0, Now, Now),
        MapState.Create(owner.TenantId, mapId, "root", "Map", owner.Actor, Now));

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class BrokenUsage : IUsageRepository
    {
        public Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken) => throw Down();

        public Task<IReadOnlyList<UsageSum>> SumForMapAsync(
            string tenantId, string mapId, CancellationToken cancellationToken) => throw Down();

        public Task<IReadOnlyList<UsageSum>> SumForUserAsync(
            string tenantId, string userId, DateTimeOffset from, DateTimeOffset until,
            CancellationToken cancellationToken) => throw Down();

        private static InvalidOperationException Down() => new("The database is down.");
    }
}
