using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Api.Security;

namespace MindMapTogether.Api.RateLimiting;

/// <summary>
/// Limits what one person can do through SignalR. The limiter of ASP.NET Core only counts HTTP
/// requests, and a connection is a single request however much is sent through it.
/// </summary>
internal sealed class HubRateLimitFilter : IHubFilter, IDisposable
{
    private readonly PartitionedRateLimiter<string> _changes;
    private readonly PartitionedRateLimiter<string> _presence;

    public HubRateLimitFilter(IOptions<RateLimitOptions> options)
    {
        _changes = PartitionedRateLimiter.Create<string, string>(
            user => RateLimitSetup.PerMinute(user, options.Value.ChangesPerMinute));
        _presence = PartitionedRateLimiter.Create<string, string>(
            user => RateLimitSetup.PerMinute(user, options.Value.PresenceUpdatesPerMinute));
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var isPresence = invocationContext.HubMethodName
            is nameof(MapHub.Typing) or nameof(MapHub.UpdatePresence) or nameof(MapHub.LeaveMap);

        return IsAllowed(isPresence ? _presence : _changes, invocationContext.Context)
            ? await next(invocationContext)
            : throw new HubException("Too many requests. Please wait a moment.");
    }

    public Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        if (!IsAllowed(_changes, context.Context))
        {
            context.Context.Abort();
            return Task.CompletedTask;
        }

        return next(context);
    }

    public void Dispose()
    {
        _changes.Dispose();
        _presence.Dispose();
    }

    private static bool IsAllowed(PartitionedRateLimiter<string> limiter, HubCallerContext context)
    {
        using var lease = limiter.AttemptAcquire(ClaimsCurrentUser.KeyOf(context.User) ?? string.Empty);
        return lease.IsAcquired;
    }
}
