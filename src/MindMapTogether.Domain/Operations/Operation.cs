using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>One entry in the ordered log of a map.</summary>
/// <param name="Status">
/// Accepted when the operation changes the map, Proposed when it only adds a suggestion.
/// Decided by <see cref="SuggestionPolicy"/>, never by the sender.
/// </param>
public sealed record Operation(
    string Id,
    string TenantId,
    string MapId,
    long Seq,
    Actor Actor,
    OperationPayload Payload,
    SuggestionStatus Status,
    string? RunId,
    string? ClientOpId,
    DateTimeOffset Timestamp)
{
    public OperationType Type => Payload.Type;
}

/// <summary>An operation together with everything it changed, including knock-on effects.</summary>
public sealed record AppliedOperation(Operation Operation, ChangeSet Changes);

/// <summary>Result of applying an operation to a <see cref="MapState"/>.</summary>
public abstract record OperationResult
{
    private OperationResult()
    {
    }

    public sealed record Applied(MapState State, ChangeSet Changes) : OperationResult;

    public sealed record Rejected(Rejection Rejection) : OperationResult;
}
