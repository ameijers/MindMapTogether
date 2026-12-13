using System.Security.Claims;
using Microsoft.Identity.Web;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Security;

/// <summary>
/// The only place that reads who somebody is from the claims of their token, both for REST and for
/// SignalR. The token has been validated before we get here.
/// </summary>
public sealed class ClaimsCurrentUser : ICurrentUser
{
    private const int MaxNameLength = 200;

    public ClaimsCurrentUser(ClaimsPrincipal principal)
    {
        TenantId = Required(principal.GetTenantId(), "tid");
        UserId = Required(principal.GetObjectId(), "oid");

        var name = principal.FindFirstValue("name") ?? principal.FindFirstValue(ClaimTypes.Name);
        name = string.IsNullOrWhiteSpace(name) ? "Unknown" : name.Trim();
        DisplayName = name.Length > MaxNameLength ? name[..MaxNameLength] : name;
    }

    public string TenantId { get; }

    public string UserId { get; }

    public string DisplayName { get; }

    public Actor Actor => new(ActorKind.Human, UserId, DisplayName);

    /// <summary>Identifies a person over all tenants. Null when nobody is signed in.</summary>
    public static string? KeyOf(ClaimsPrincipal? principal) =>
        principal?.GetTenantId() is { Length: > 0 } tenantId && principal.GetObjectId() is { Length: > 0 } userId
            ? $"{tenantId}:{userId}"
            : null;

    private static string Required(string? value, string claim) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"The token has no '{claim}' claim.")
            : value;
}
