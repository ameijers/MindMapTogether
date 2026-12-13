using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Maps;

/// <summary>
/// An agent's proposal to change something that already exists, such as a rename, move or merge.
/// Proposed new nodes and cross-links are not stored here: they are on the map with status Proposed.
/// </summary>
/// <param name="Id">Id of the operation that proposed the change.</param>
/// <param name="Seq">Sequence number of that operation; proposals are accepted in this order.</param>
/// <param name="Payload">What is carried out when a human accepts the proposal.</param>
public sealed record ProposedChange(
    string Id,
    long Seq,
    OperationPayload Payload,
    SuggestionStatus Status,
    Actor CreatedBy,
    string? RunId,
    DateTimeOffset CreatedAt);
