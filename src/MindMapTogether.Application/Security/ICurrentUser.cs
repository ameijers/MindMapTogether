using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Security;

/// <summary>The signed-in person. Always comes from the token, never from anything else a client sends.</summary>
public interface ICurrentUser
{
    string TenantId { get; }

    string UserId { get; }

    string DisplayName { get; }

    /// <summary>The same person, as the author of changes and messages.</summary>
    Actor Actor { get; }
}
