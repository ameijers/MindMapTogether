using Microsoft.AspNetCore.SignalR;
using MindMapTogether.Api.Security;

namespace MindMapTogether.Api.Hubs;

/// <summary>Tells SignalR who is on a connection. User ids are only unique together with their tenant.</summary>
internal sealed class UserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => ClaimsCurrentUser.KeyOf(connection.User);
}
