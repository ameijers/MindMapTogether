using System.Security.Claims;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Api.Security;

namespace MindMapTogether.Api.Tests;

/// <summary>Two tenants can have a map with the same id. They must never see or hear each other.</summary>
public sealed class PresenceTrackerTests
{
    private readonly PresenceTracker _presence = new();

    [Fact]
    public void People_on_the_same_map_id_in_another_tenant_are_not_shown()
    {
        _presence.Join("connection-1", User(TestTokens.TenantId), "map");
        _presence.Join("connection-2", User(TestTokens.OtherTenantId), "map");

        _presence.On(TestTokens.TenantId, "map").ShouldHaveSingleItem();
        _presence.On(TestTokens.TenantId, "other-map").ShouldBeEmpty();
    }

    [Fact]
    public void Events_go_to_the_map_of_one_tenant() =>
        MapHub.GroupOf(TestTokens.TenantId, "map").ShouldNotBe(MapHub.GroupOf(TestTokens.OtherTenantId, "map"));

    [Fact]
    public void Same_user_id_in_another_tenant_is_another_person() =>
        ClaimsCurrentUser.KeyOf(Principal(TestTokens.TenantId))
            .ShouldNotBe(ClaimsCurrentUser.KeyOf(Principal(TestTokens.OtherTenantId)));

    private static ClaimsCurrentUser User(string tenantId) => new(Principal(tenantId));

    private static ClaimsPrincipal Principal(string tenantId) =>
        new(new ClaimsIdentity([new Claim("tid", tenantId), new Claim("oid", "alice")], "test"));
}
