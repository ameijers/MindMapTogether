using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Security;

/// <summary>People need a role on the map (README section 6.2); agents must be switched on for it.</summary>
public sealed class MapAuthorization(IMapRepository maps) : IMapAuthorization
{
    public async Task<AccessDecision> CheckAsync(
        string tenantId, string mapId, Actor actor, MapAccess access, CancellationToken cancellationToken)
    {
        var map = await maps.GetAsync(tenantId, mapId, cancellationToken);
        return map is null ? AccessDecision.NotFound : Decide(map, actor, access);
    }

    private static AccessDecision Decide(Map map, Actor actor, MapAccess access) => actor.Kind switch
    {
        ActorKind.Human => map.RoleOf(actor.Id) is not { } role
            ? AccessDecision.NotFound
            : Allow(role >= MinimumRole(access)),
        ActorKind.Agent => Allow(
            access != MapAccess.Manage
            && map.Settings.EnabledAgents.Contains(actor.Id, StringComparer.OrdinalIgnoreCase)),
        _ => AccessDecision.Forbidden,
    };

    private static MapRole MinimumRole(MapAccess access) => access switch
    {
        MapAccess.Read => MapRole.Viewer,
        MapAccess.Edit => MapRole.Editor,
        _ => MapRole.Owner,
    };

    private static AccessDecision Allow(bool allowed) => allowed ? AccessDecision.Allowed : AccessDecision.Forbidden;
}
