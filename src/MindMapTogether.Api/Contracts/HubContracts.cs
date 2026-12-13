using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Api.Contracts;

/// <summary>
/// What a client gets when it joins a map. Events after <paramref name="Version"/> follow by
/// themselves; everything up to it is in the snapshot and the operation log.
/// </summary>
/// <param name="PresenceId">Identifies this connection in <see cref="PresenceResponse"/>.</param>
public sealed record JoinedMapResponse(
    string MapId, long Version, MapRole MyRole, string PresenceId, IReadOnlyList<PresenceResponse> Present);

/// <param name="PresenceId">One per connection: somebody with two browser tabs is there twice.</param>
/// <param name="IsOnline">False when this connection has left the map.</param>
public sealed record PresenceResponse(
    string MapId,
    string PresenceId,
    string UserId,
    string DisplayName,
    bool IsOnline,
    bool IsTyping,
    Position? Cursor,
    IReadOnlyList<string> SelectedNodeIds);

public sealed record OperationRejectedResponse(
    string MapId, string? ClientOpId, RejectionReason Reason, string Message);

// The messages below are sent from build step 5 on, when agents and documents are added.

public sealed record ChatMessageDeltaResponse(string MapId, string MessageId, string Delta);

public sealed record RunStatusResponse(
    string MapId, string RunId, RunStatus Status, int RoundsCompleted, int RoundsRequested, decimal CostSoFar);

public sealed record UsageResponse(string MapId, string? RunId, decimal RunCost, decimal MapCost, string Currency);

public sealed record DocumentStatusResponse(string MapId, string DocumentId, DocumentStatus Status, string? Error);
