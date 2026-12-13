using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Security;

public enum MapAccess
{
    /// <summary>See the map and take part in the chat.</summary>
    Read,

    /// <summary>Change what is on the map.</summary>
    Edit,

    /// <summary>Change the settings and delete the map.</summary>
    Manage,
}

public enum AccessDecision
{
    Allowed,

    /// <summary>The actor takes part in this map, but may not do this.</summary>
    Forbidden,

    /// <summary>The map does not exist, or the actor does not take part in it. Callers do not tell which.</summary>
    NotFound,
}

/// <summary>Decides who may do what on a map.</summary>
public interface IMapAuthorization
{
    Task<AccessDecision> CheckAsync(
        string tenantId, string mapId, Actor actor, MapAccess access, CancellationToken cancellationToken);
}
