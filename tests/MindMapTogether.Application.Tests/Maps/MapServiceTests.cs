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
    private readonly MapService _service;

    public MapServiceTests() =>
        _service = new MapService(
            _store, _store, new MapAuthorization(_store), new DocumentBacklog(), TimeProvider.System);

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

    private async Task<Map> CreateAsync(NewMap request) =>
        (await _service.CreateAsync(Alice, request, Cancel)).Value.ShouldNotBeNull();
}
