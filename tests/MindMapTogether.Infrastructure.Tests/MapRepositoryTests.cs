using Microsoft.Azure.Cosmos;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Infrastructure.Cosmos;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class MapRepositoryTests(CosmosFixture cosmos)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Containers_have_the_partition_keys_the_code_relies_on()
    {
        await ShouldHaveKeyAsync(cosmos.Containers.Maps, "/tenantId");
        await ShouldHaveKeyAsync(cosmos.Containers.MapContent, "/tenantId", "/mapId");
        await ShouldHaveKeyAsync(cosmos.Containers.Runs, "/tenantId", "/mapId");
        await ShouldHaveKeyAsync(
            cosmos.Containers.Maps.Database.GetContainer(CosmosContainers.UsageName), "/tenantId");
    }

    [Fact]
    public async Task Map_and_first_state_come_back_as_they_were_saved()
    {
        var map = await TestMap.CreateAsync(cosmos);

        var stored = (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();
        stored.ShouldHaveContentOf(map.Map);

        var state = (await cosmos.Maps.GetStateAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();
        state.Version.ShouldBe(0);
        state.Nodes[TestMap.Root].Label.ShouldBe(map.Map.Title);
        MapInvariants.FindViolations(state).ShouldBeEmpty();
    }

    [Fact]
    public async Task List_has_the_maps_of_one_member_latest_first()
    {
        var first = await TestMap.CreateAsync(cosmos, mapId: "first");
        await TestMap.CreateAsync(cosmos, first.TenantId, "second");
        await first.AppliedAsync(TestMap.Alice, new AddNodePayload("a", TestMap.Root, "A"));

        (await cosmos.Maps.ListForMemberAsync(first.TenantId, "bob", Cancel))
            .Select(map => map.Id).ShouldBe(["first", "second"]);
        (await cosmos.Maps.ListForMemberAsync(first.TenantId, "carol", Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_changes_only_the_given_fields_and_keeps_version_and_phase()
    {
        var map = await TestMap.CreateAsync(cosmos);
        await map.AppliedAsync(TestMap.Alice, new SetPhasePayload(Phase.Diverge));
        var later = DateTimeOffset.UtcNow.AddMinutes(1);
        var settings = MapService.DefaultSettings with { RunBudget = 2.5m, EnabledAgents = ["critic"] };

        var updated = (await cosmos.Maps.UpdateAsync(
            map.TenantId, map.MapId, new MapUpdate("New title", null, OutcomeType.Decision, settings), later,
            Cancel)).ShouldNotBeNull();

        (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldHaveContentOf(updated);
        updated.Title.ShouldBe("New title");
        updated.Goal.ShouldBe("Goal");
        updated.OutcomeType.ShouldBe(OutcomeType.Decision);
        updated.Settings.ShouldHaveContentOf(settings);
        updated.UpdatedAt.ShouldBe(later);
        updated.Version.ShouldBe(1);
        updated.Phase.ShouldBe(Phase.Diverge);

        // One setting, without touching the others.
        (await cosmos.Maps.UpdateAsync(
            map.TenantId, map.MapId, new MapUpdate(WebResearchEnabled: true), later, Cancel))
            .ShouldNotBeNull().Settings.ShouldHaveContentOf(settings with { WebResearchEnabled = true });
        (await cosmos.Maps.UpdateAsync(
            TestMap.NewTenant(), map.MapId, new MapUpdate(WebResearchEnabled: false), later, Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Deleted_map_cannot_be_found_changed_or_deleted_again()
    {
        var map = await TestMap.CreateAsync(cosmos);

        (await cosmos.Maps.DeleteAsync(map.TenantId, map.MapId, DateTimeOffset.UtcNow, Cancel)).ShouldBeTrue();

        (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.ListForMemberAsync(map.TenantId, "alice", Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.UpdateAsync(map.TenantId, map.MapId, new MapUpdate("X"), DateTimeOffset.UtcNow, Cancel))
            .ShouldBeNull();
        (await cosmos.Maps.DeleteAsync(map.TenantId, map.MapId, DateTimeOffset.UtcNow, Cancel)).ShouldBeFalse();
        (await map.SubmitAsync(TestMap.Alice, new AddNodePayload("a", TestMap.Root, "A")))
            .ShouldBeOfType<Application.Operations.SubmitResult.Rejected>()
            .Rejection.Reason.ShouldBe(RejectionReason.MapNotFound);
    }

    [Fact]
    public async Task Deleted_maps_of_the_owner_are_listed_and_can_be_restored()
    {
        var map = await TestMap.CreateAsync(cosmos);
        var other = await TestMap.CreateAsync(cosmos, map.TenantId, "other");
        await map.AppliedAsync(TestMap.Alice, new AddNodePayload("a", TestMap.Root, "A"));
        var deletedAt = DateTimeOffset.UtcNow;
        await cosmos.Maps.DeleteAsync(map.TenantId, map.MapId, deletedAt, Cancel);

        var deleted = (await cosmos.Maps.ListDeletedAsync(map.TenantId, "alice", deletedAt.AddDays(-1), Cancel))
            .ShouldHaveSingleItem();
        deleted.Map.Id.ShouldBe(map.MapId);
        deleted.DeletedAt.ShouldBe(deletedAt);
        (await cosmos.Maps.ListDeletedAsync(map.TenantId, "alice", deletedAt.AddSeconds(1), Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.ListDeletedAsync(map.TenantId, "bob", deletedAt.AddDays(-1), Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.RestoreAsync(map.TenantId, other.MapId, Cancel)).ShouldBeNull();

        (await cosmos.Maps.RestoreAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull().Id.ShouldBe(map.MapId);

        (await cosmos.Maps.GetStateAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull().Nodes.ShouldContainKey("a");
        (await cosmos.Maps.ListForMemberAsync(map.TenantId, "alice", Cancel)).Count.ShouldBe(2);
        (await cosmos.Maps.ListDeletedAsync(map.TenantId, "alice", deletedAt.AddDays(-1), Cancel)).ShouldBeEmpty();
        (await cosmos.Maps.RestoreAsync(map.TenantId, map.MapId, Cancel)).ShouldBeNull();
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("a?b#c")]
    [InlineData(" ")]
    [InlineData("missing")]
    public async Task Any_unknown_id_simply_does_not_exist(string mapId)
    {
        var tenantId = TestMap.NewTenant();

        (await cosmos.Maps.GetAsync(tenantId, mapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.GetStateAsync(tenantId, mapId, Cancel)).ShouldBeNull();
        (await cosmos.Maps.DeleteAsync(tenantId, mapId, DateTimeOffset.UtcNow, Cancel)).ShouldBeFalse();
    }

    private static async Task ShouldHaveKeyAsync(Container container, params string[] paths) =>
        (await container.ReadContainerAsync(cancellationToken: Cancel)).Resource.PartitionKeyPaths.ShouldBe(paths);
}
