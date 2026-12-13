using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests;

internal sealed record TestUser(string TenantId, string UserId, string DisplayName) : ICurrentUser
{
    public TestUser(string userId)
        : this("tenant-1", userId, userId)
    {
    }

    public Actor Actor => new(ActorKind.Human, UserId, DisplayName);
}
