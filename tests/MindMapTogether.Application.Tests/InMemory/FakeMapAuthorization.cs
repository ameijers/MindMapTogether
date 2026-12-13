using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.InMemory;

/// <summary>Allows everybody, except the actors a test blocks.</summary>
internal sealed class FakeMapAuthorization : IMapAuthorization
{
    public HashSet<string> BlockedActorIds { get; } = [];

    public List<MapAccess> Requested { get; } = [];

    public Task<AccessDecision> CheckAsync(
        string tenantId, string mapId, Actor actor, MapAccess access, CancellationToken cancellationToken)
    {
        lock (Requested)
        {
            Requested.Add(access);
        }

        return Task.FromResult(
            BlockedActorIds.Contains(actor.Id) ? AccessDecision.Forbidden : AccessDecision.Allowed);
    }
}
