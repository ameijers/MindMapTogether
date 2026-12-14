using MindMapTogether.Api.Contracts;

namespace MindMapTogether.Api.Hubs;

/// <summary>The events a client can receive (README section 14). The method names are the event names.</summary>
public interface IMapClient
{
    Task OperationApplied(OperationResponse operation);

    /// <summary>Only sent to whoever submitted the operation.</summary>
    Task OperationRejected(OperationRejectedResponse rejection);

    Task ChatMessagePosted(ChatMessageResponse message);

    Task ChatMessageDelta(ChatMessageDeltaResponse delta);

    Task PresenceChanged(PresenceResponse presence);

    Task RunStatusChanged(RunStatusResponse run);

    Task UsageUpdated(UsageResponse usage);

    Task DocumentStatusChanged(DocumentStatusResponse document);

    Task TeamStatusChanged(TeamStatusResponse team);

    Task MapSettingsChanged(MapSettingsResponse settings);
}
