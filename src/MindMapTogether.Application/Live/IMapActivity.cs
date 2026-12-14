namespace MindMapTogether.Application.Live;

/// <summary>What people are doing on a map right now.</summary>
public interface IMapActivity
{
    bool IsAnyoneTyping(string tenantId, string mapId);
}
