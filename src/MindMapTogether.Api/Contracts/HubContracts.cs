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
/// <param name="Writing">What an agent was already writing, as one piece.</param>
public sealed record JoinedMapResponse(
    string MapId, long Version, MapRole MyRole, string PresenceId, IReadOnlyList<PresenceResponse> Present,
    ChatMessageDeltaResponse? Writing);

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

/// <summary>
/// A piece of a message that an agent is still writing. The first one is empty: the agent has started.
/// The complete message follows as ChatMessagePosted, with the same id.
/// </summary>
/// <param name="Offset">Position of this piece in the text, to notice that earlier pieces were missed.</param>
/// <param name="IsCancelled">No message will follow; forget what was received.</param>
public sealed record ChatMessageDeltaResponse(
    string MapId, string MessageId, Actor Author, int Offset, string Delta, bool IsCancelled);

/// <param name="Status">Null when the document was deleted.</param>
public sealed record DocumentStatusResponse(string MapId, string DocumentId, DocumentStatus? Status, string? Error);

// The messages below are sent from build step 8 on.

public sealed record RunStatusResponse(
    string MapId, string RunId, RunStatus Status, int RoundsCompleted, int RoundsRequested, decimal CostSoFar);

public sealed record UsageResponse(string MapId, string? RunId, decimal RunCost, decimal MapCost, string Currency);
