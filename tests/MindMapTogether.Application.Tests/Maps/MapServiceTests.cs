using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.Maps;

public sealed class MapServiceTests
{
    private static readonly TestUser Alice = new("alice");
    private static readonly TestUser Bob = new("bob");

    private readonly InMemoryMapStore _store = new();
    private readonly Clock _clock = new();
    private readonly MapService _service;

    public MapServiceTests() =>
        _service = new MapService(_store, _store, new MapAuthorization(_store), new DocumentBacklog(), _clock);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_map_has_a_root_node_with_the_title_and_its_creator_as_owner()
    {
        var map = await CreateAsync(new NewMap("  Launch  ", "A plan", OutcomeType.Plan));

        map.Title.ShouldBe("Launch");
        map.Goal.ShouldBe("A plan");
        map.OwnerId.ShouldBe("alice");
        map.RoleOf("alice").ShouldBe(MapRole.Owner);
        map.TenantId.ShouldBe(Alice.TenantId);

        var state = (await _service.GetStateAsync(Alice, map.Id, Cancel)).Value.ShouldNotBeNull();
        state.Version.ShouldBe(0);
        state.Nodes.Values.ShouldHaveSingleItem().Label.ShouldBe("Launch");
        state.Nodes.Keys.ShouldBe([state.RootNodeId]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Map_needs_a_title(string? title) =>
        (await _service.CreateAsync(Alice, new NewMap(title!), Cancel)).Status.ShouldBe(ServiceStatus.Invalid);

    [Fact]
    public async Task Title_and_goal_have_a_maximum_length()
    {
        (await _service.CreateAsync(Alice, new NewMap(new string('x', 201)), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
        (await _service.CreateAsync(Alice, new NewMap("Map", new string('x', 4_001)), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task Only_own_maps_are_listed()
    {
        var map = await CreateAsync(new NewMap("Mine"));

        (await _service.ListAsync(Alice, Cancel)).Select(item => item.Id).ShouldBe([map.Id]);
        (await _service.ListAsync(Bob, Cancel)).ShouldBeEmpty();
        (await _service.ListAsync(Alice with { TenantId = "tenant-2" }, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_changes_only_the_given_fields()
    {
        var map = await CreateAsync(new NewMap("Old", "Goal"));
        var settings = map.Settings with { RunBudget = 2.5m };

        var updated = (await _service.UpdateAsync(
            Alice, map.Id, new MapUpdate(Title: " New ", Settings: settings), Cancel)).Value.ShouldNotBeNull();

        updated.Title.ShouldBe("New");
        updated.Goal.ShouldBe("Goal");
        updated.Settings.RunBudget.ShouldBe(2.5m);
    }

    [Fact]
    public async Task Budgets_can_be_changed_one_by_one()
    {
        var map = await CreateAsync(new NewMap("Map"));

        var updated = (await _service.UpdateAsync(
            Alice, map.Id, new MapUpdate(MapBudget: 25m), Cancel)).Value.ShouldNotBeNull();

        (updated.Settings.RunBudget, updated.Settings.MapBudget).ShouldBe((1m, 25m));
        foreach (var update in new[] { new MapUpdate(MapBudget: -1m), new MapUpdate(RunBudget: 1_001m) })
        {
            (await _service.UpdateAsync(Alice, map.Id, update, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
        }
    }

    [Fact]
    public async Task Update_is_validated()
    {
        var map = await CreateAsync(new NewMap("Map"));

        MapUpdate[] invalid =
        [
            new(),
            new(Title: " "),
            new(OutcomeType: (OutcomeType)99),
            new(Settings: map.Settings with { RunBudget = -1 }),
            new(Settings: map.Settings with { MapBudget = MapService.MaxBudget + 1 }),
            new(Settings: map.Settings with { EnabledAgents = [""] }),
            new(Settings: map.Settings with { DefaultAcceptancePolicy = (AcceptancePolicy)99 }),
            new(Settings: map.Settings with { Layout = (MapLayout)99 }),
            new(Layout: (MapLayout)99),
        ];

        foreach (var update in invalid)
        {
            (await _service.UpdateAsync(Alice, map.Id, update, Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid, update.ToString());
        }
    }

    [Fact]
    public async Task Deleted_map_is_gone_for_everybody()
    {
        var map = await CreateAsync(new NewMap("Map"));

        (await _service.DeleteAsync(Alice, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.Ok);

        (await _service.GetAsync(Alice, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.GetStateAsync(Alice, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.DeleteAsync(Alice, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.ListAsync(Alice, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Stranger_cannot_tell_that_a_map_exists()
    {
        var map = await CreateAsync(new NewMap("Map"));

        (await _service.GetAsync(Bob, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.GetStateAsync(Bob, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.GetOperationsSinceAsync(Bob, map.Id, 0, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.UpdateAsync(Bob, map.Id, new MapUpdate("X"), Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.DeleteAsync(Bob, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
    }

    [Fact]
    public async Task Editors_change_the_layout_and_the_brief_but_no_other_setting()
    {
        var map = await CreateAsync(new NewMap("Map"));
        var withBob = map with
        {
            Id = "shared",
            Members = [.. map.Members, new MapMember(Bob.UserId, "Bob", MapRole.Editor), new MapMember("carol", "Carol", MapRole.Viewer)],
        };
        _store.Add(withBob, MapState.Create(Alice.TenantId, "shared", "root", "Map", Alice.Actor, _clock.Now));

        var updated = (await _service.UpdateAsync(Bob, "shared", new MapUpdate(Layout: MapLayout.Down), Cancel))
            .Value.ShouldNotBeNull();

        (updated.Settings.Layout, updated.Settings.MapBudget).ShouldBe((MapLayout.Down, map.Settings.MapBudget));
        (await _service.UpdateAsync(Bob, "shared", new MapUpdate(Layout: MapLayout.Right, MapBudget: 5m), Cancel))
            .Status.ShouldBe(ServiceStatus.Forbidden);
        (await _service.UpdateAsync(new TestUser("carol"), "shared", new MapUpdate(Layout: MapLayout.Right), Cancel))
            .Status.ShouldBe(ServiceStatus.Forbidden);

        var briefed = (await _service.UpdateAsync(Bob, "shared", new MapUpdate(Brief: "  40 guests, in June.  "), Cancel))
            .Value.ShouldNotBeNull();
        briefed.Settings.Brief.ShouldBe("40 guests, in June.");
        (await _service.UpdateAsync(Bob, "shared", new MapUpdate(Brief: "x", Reach: AgentReach.Deep), Cancel))
            .Status.ShouldBe(ServiceStatus.Forbidden);
        (await _service.UpdateAsync(new TestUser("carol"), "shared", new MapUpdate(Brief: "x"), Cancel))
            .Status.ShouldBe(ServiceStatus.Forbidden);
        IReadOnlyList<AgentModelChoice> choices = [new("explorer", "fast-model", ThinkingLevel.High)];
        (await _service.UpdateAsync(Bob, "shared", new MapUpdate(AgentModels: choices), Cancel))
            .Status.ShouldBe(ServiceStatus.Forbidden);
    }

    [Fact]
    public async Task Brief_and_choices_of_models_are_checked_and_kept()
    {
        var map = await CreateAsync(new NewMap("Map"));
        map.Settings.Brief.ShouldBeEmpty();

        (await _service.UpdateAsync(Alice, map.Id, new MapUpdate(Brief: new string('x', MapSettings.MaxBriefLength + 1)), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
        (await _service.UpdateAsync(Alice, map.Id, new MapUpdate(AgentModels: [new("explorer", "fast-model", (ThinkingLevel)9)]), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
        (await _service.UpdateAsync(Alice, map.Id, new MapUpdate(AgentModels:
            [new("explorer", "fast-model", ThinkingLevel.Low), new("Explorer", "fast-model", ThinkingLevel.High)]), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);

        IReadOnlyList<AgentModelChoice> choices = [new("critic", "fast-model", ThinkingLevel.High)];
        var updated = (await _service.UpdateAsync(Alice, map.Id, new MapUpdate(AgentModels: choices), Cancel))
            .Value.ShouldNotBeNull();
        updated.Settings.AgentModels.ShouldBe(choices);
        (await _service.UpdateAsync(Alice, map.Id, new MapUpdate(AgentModels: []), Cancel))
            .Value.ShouldNotBeNull().Settings.AgentModels.ShouldBeEmpty();
    }

    [Fact]
    public async Task Owner_brings_a_deleted_map_back_within_30_days()
    {
        var kept = await CreateAsync(new NewMap("Kept"));
        var old = await CreateAsync(new NewMap("Old"));
        var recent = await CreateAsync(new NewMap("Recent"));
        await _service.DeleteAsync(Alice, old.Id, Cancel);
        _clock.Now += TimeSpan.FromDays(10);
        await _service.DeleteAsync(Alice, recent.Id, Cancel);
        _clock.Now += TimeSpan.FromDays(21);

        (await _service.ListDeletedAsync(Alice, Cancel)).Select(deleted => deleted.Map.Id).ShouldBe([recent.Id]);
        (await _service.RestoreAsync(Alice, old.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.RestoreAsync(Alice, kept.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.RestoreAsync(Alice, recent.Id, Cancel)).Status.ShouldBe(ServiceStatus.Ok);

        (await _service.GetStateAsync(Alice, recent.Id, Cancel)).Status.ShouldBe(ServiceStatus.Ok);
        (await _service.ListDeletedAsync(Alice, Cancel)).ShouldBeEmpty();
        (await _service.RestoreAsync(Alice, recent.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
    }

    [Fact]
    public async Task Only_the_owner_sees_and_restores_a_deleted_map()
    {
        var map = await CreateAsync(new NewMap("Map"));
        await _service.DeleteAsync(Alice, map.Id, Cancel);

        (await _service.ListDeletedAsync(Bob, Cancel)).ShouldBeEmpty();
        (await _service.RestoreAsync(Bob, map.Id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _service.ListDeletedAsync(new TestUser("other-tenant", "alice", "Alice"), Cancel)).ShouldBeEmpty();
        (await _service.RestoreAsync(new TestUser("other-tenant", "alice", "Alice"), map.Id, Cancel))
            .Status.ShouldBe(ServiceStatus.NotFound);
    }

    private async Task<Map> CreateAsync(NewMap request) =>
        (await _service.CreateAsync(Alice, request, Cancel)).Value.ShouldNotBeNull();

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
