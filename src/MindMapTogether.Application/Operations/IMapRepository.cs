using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Operations;

/// <summary>Reads maps. Returns null for a map of another tenant, as if it does not exist.</summary>
public interface IMapRepository
{
    Task<Map?> GetAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    Task<MapState?> GetStateAsync(string tenantId, string mapId, CancellationToken cancellationToken);
}
