using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Operations;

public enum MapAccess { Read, Edit, Manage }

/// <summary>Decides who may do what on a map.</summary>
public interface IMapAuthorization
{
    Task<bool> IsAllowedAsync(
        string tenantId, string mapId, Actor actor, MapAccess access, CancellationToken cancellationToken);
}
