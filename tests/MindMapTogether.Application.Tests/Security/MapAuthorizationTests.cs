using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.Security;

public sealed class MapAuthorizationTests
{
    private const string Tenant = "tenant-1";
    private const string MapId = "map";

    private readonly InMemoryMapStore _store = new();
    private readonly MapAuthorization _authorization;

    public MapAuthorizationTests()
    {
        _authorization = new MapAuthorization(_store);
        var owner = new Actor(ActorKind.Human, "owner", "Owner");
        _store.Add(
            new Map(
                MapId, Tenant, "Map", "", OutcomeType.Free, Phase.Seed, owner.Id,
                [
                    new MapMember("owner", "Owner", MapRole.Owner),
                    new MapMember("editor", "Editor", MapRole.Editor),
                    new MapMember("viewer", "Viewer", MapRole.Viewer),
                ],
                MapService.DefaultSettings with { EnabledAgents = ["explorer"] },
                0, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch),
            MapState.Create(Tenant, MapId, "root", "Map", owner, DateTimeOffset.UnixEpoch));
    }

    [Theory]
    [InlineData("viewer", MapAccess.Read, AccessDecision.Allowed)]
    [InlineData("viewer", MapAccess.Edit, AccessDecision.Forbidden)]
    [InlineData("viewer", MapAccess.Manage, AccessDecision.Forbidden)]
    [InlineData("editor", MapAccess.Read, AccessDecision.Allowed)]
    [InlineData("editor", MapAccess.Edit, AccessDecision.Allowed)]
    [InlineData("editor", MapAccess.Manage, AccessDecision.Forbidden)]
    [InlineData("owner", MapAccess.Read, AccessDecision.Allowed)]
    [InlineData("owner", MapAccess.Edit, AccessDecision.Allowed)]
    [InlineData("owner", MapAccess.Manage, AccessDecision.Allowed)]
    [InlineData("stranger", MapAccess.Read, AccessDecision.NotFound)]
    [InlineData("stranger", MapAccess.Manage, AccessDecision.NotFound)]
    public async Task People_are_judged_by_their_role(string userId, MapAccess access, AccessDecision expected) =>
        (await CheckAsync(ActorKind.Human, userId, access)).ShouldBe(expected);

    [Theory]
    [InlineData("explorer", MapAccess.Read, AccessDecision.Allowed)]
    [InlineData("Explorer", MapAccess.Edit, AccessDecision.Allowed)]
    [InlineData("explorer", MapAccess.Manage, AccessDecision.Forbidden)]
    [InlineData("critic", MapAccess.Read, AccessDecision.Forbidden)]
    [InlineData("owner", MapAccess.Read, AccessDecision.Forbidden)]
    public async Task Agents_must_be_switched_on_and_never_manage(
        string agentId, MapAccess access, AccessDecision expected) =>
        (await CheckAsync(ActorKind.Agent, agentId, access)).ShouldBe(expected);

    [Fact]
    public async Task Person_with_the_name_of_an_agent_gets_no_access() =>
        (await CheckAsync(ActorKind.Human, "explorer", MapAccess.Read)).ShouldBe(AccessDecision.NotFound);

    [Theory]
    [InlineData("tenant-2", MapId)]
    [InlineData(Tenant, "other-map")]
    public async Task Membership_counts_for_one_map_in_one_tenant(string tenantId, string mapId) =>
        (await _authorization.CheckAsync(
                tenantId, mapId, new Actor(ActorKind.Human, "owner", "Owner"), MapAccess.Read,
                TestContext.Current.CancellationToken))
            .ShouldBe(AccessDecision.NotFound);

    private Task<AccessDecision> CheckAsync(ActorKind kind, string id, MapAccess access) =>
        _authorization.CheckAsync(
            Tenant, MapId, new Actor(kind, id, id), access, TestContext.Current.CancellationToken);
}
