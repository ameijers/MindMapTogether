using System.Collections.Concurrent;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Hubs;

/// <summary>
/// Remembers who has which map open. Kept in memory, because it only matters while people are
/// connected. This works for one API instance; more instances need a shared store.
/// </summary>
public sealed class PresenceTracker : IMapActivity
{
    private readonly ConcurrentDictionary<string, Entry> _byConnection = new(StringComparer.Ordinal);

    public PresenceResponse Join(string connectionId, ICurrentUser user, string mapId)
    {
        // Not the connection id: that is nobody else's business.
        var presence = new PresenceResponse(
            mapId, Guid.NewGuid().ToString("N"), user.UserId, user.DisplayName, IsOnline: true, IsTyping: false,
            Cursor: null, SelectedNodeIds: []);
        _byConnection[connectionId] = new Entry(user.TenantId, presence);
        return presence;
    }

    /// <summary>Returns null when this connection has not joined a map.</summary>
    public PresenceResponse? Find(string connectionId) => _byConnection.GetValueOrDefault(connectionId)?.Presence;

    /// <summary>Returns null when this connection has not joined a map, or just left it.</summary>
    public PresenceResponse? Update(string connectionId, Func<PresenceResponse, PresenceResponse> change)
    {
        while (_byConnection.TryGetValue(connectionId, out var current))
        {
            var changed = current with { Presence = change(current.Presence) };
            if (_byConnection.TryUpdate(connectionId, changed, current))
            {
                return changed.Presence;
            }
        }

        return null;
    }

    /// <summary>Returns the last known presence, now offline.</summary>
    public PresenceResponse? Leave(string connectionId) =>
        _byConnection.TryRemove(connectionId, out var entry)
            ? entry.Presence with { IsOnline = false, IsTyping = false, Cursor = null, SelectedNodeIds = [] }
            : null;

    public IReadOnlyList<PresenceResponse> On(string tenantId, string mapId) =>
        [.. _byConnection.Values
            .Where(entry => entry.TenantId == tenantId && entry.Presence.MapId == mapId)
            .Select(entry => entry.Presence)];

    public bool IsAnyoneTyping(string tenantId, string mapId) =>
        _byConnection.Values.Any(entry =>
            entry.TenantId == tenantId && entry.Presence.MapId == mapId && entry.Presence.IsTyping);

    private sealed record Entry(string TenantId, PresenceResponse Presence);
}
