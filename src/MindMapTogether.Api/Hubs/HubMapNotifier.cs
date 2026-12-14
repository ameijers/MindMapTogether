using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Hubs;

/// <summary>Sends news to everybody who has joined the map, for the hub itself and for the agents.</summary>
public sealed class HubMapNotifier(IHubContext<MapHub, IMapClient> hub) : IMapNotifier
{
    /// <summary>Per map the message that an agent is writing now. Agents speak one after the other.</summary>
    private readonly ConcurrentDictionary<(string TenantId, string MapId), ChatMessageDeltaResponse> _writing = new();

    /// <summary>For somebody who joins halfway: everything that was written so far, as one piece.</summary>
    public ChatMessageDeltaResponse? WritingOn(string tenantId, string mapId) =>
        _writing.GetValueOrDefault((tenantId, mapId));

    public Task OperationAppliedAsync(AppliedOperation operation) =>
        On(operation.Operation.TenantId, operation.Operation.MapId)
            .OperationApplied(OperationResponse.From(operation));

    public Task MessagePostedAsync(ChatMessage message)
    {
        Finish(message.TenantId, message.MapId, message.Id);
        return On(message.TenantId, message.MapId).ChatMessagePosted(ChatMessageResponse.From(message));
    }

    public Task MessageDeltaAsync(MessageDelta delta)
    {
        var piece = new ChatMessageDeltaResponse(
            delta.MapId, delta.MessageId, delta.Author, delta.Offset, delta.Text, delta.IsCancelled);
        if (delta.IsCancelled)
        {
            Finish(delta.TenantId, delta.MapId, delta.MessageId);
        }
        else
        {
            _writing.AddOrUpdate(
                (delta.TenantId, delta.MapId), piece,
                (_, sofar) => sofar.MessageId == piece.MessageId
                    ? sofar with { Delta = sofar.Delta + piece.Delta }
                    : piece);
        }

        return On(delta.TenantId, delta.MapId).ChatMessageDelta(piece);
    }

    public Task DocumentChangedAsync(DocumentChange change) =>
        On(change.TenantId, change.MapId).DocumentStatusChanged(
            new DocumentStatusResponse(change.MapId, change.DocumentId, change.Status, change.Error));

    private void Finish(string tenantId, string mapId, string messageId)
    {
        if (WritingOn(tenantId, mapId)?.MessageId == messageId)
        {
            _writing.TryRemove((tenantId, mapId), out _);
        }
    }

    private IMapClient On(string tenantId, string mapId) => hub.Clients.Group(MapHub.GroupOf(tenantId, mapId));
}
