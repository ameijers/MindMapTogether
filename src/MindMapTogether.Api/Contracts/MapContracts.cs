using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Contracts;

// What clients see. Kept apart from the domain, so that internal data such as the tenant and the
// changes that an undo carries along stay on the server.

/// <param name="MyRole">The role of the person who asks.</param>
public sealed record MapResponse(
    string Id,
    string Title,
    string Goal,
    OutcomeType OutcomeType,
    Phase Phase,
    long Version,
    MapRole MyRole,
    IReadOnlyList<MapMember> Members,
    MapSettings Settings,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static MapResponse From(Map map, string userId) => new(
        map.Id, map.Title, map.Goal, map.OutcomeType, map.Phase, map.Version,
        map.RoleOf(userId) ?? MapRole.Viewer, map.Members, map.Settings, map.CreatedAt, map.UpdatedAt);
}

/// <param name="DeletedAt">The owner can bring the map back until 30 days after this.</param>
public sealed record DeletedMapResponse(MapResponse Map, DateTimeOffset DeletedAt);

/// <summary>What is on the map now. Removed items and settled proposals are left out.</summary>
public sealed record SnapshotResponse(
    string MapId,
    long Version,
    string RootNodeId,
    Phase Phase,
    IReadOnlyList<Node> Nodes,
    IReadOnlyList<Edge> Edges,
    IReadOnlyList<ProposedChange> ProposedChanges,
    Outcome Outcome)
{
    public static SnapshotResponse From(MapState state) => new(
        state.MapId,
        state.Version,
        state.RootNodeId,
        state.Phase,
        [.. state.Nodes.Values.Where(node => node.IsActive())],
        [.. state.Edges.Values.Where(edge => edge.IsActive())],
        [.. state.ProposedChanges.Values.Where(change => change.Status == SuggestionStatus.Proposed)],
        state.Outcome);
}

/// <summary>An operation with its result, so that clients do not need a copy of the rules.</summary>
public sealed record OperationResponse(
    string Id,
    string MapId,
    long Seq,
    OperationType Type,
    Actor Actor,
    OperationPayload Payload,
    SuggestionStatus Status,
    string? RunId,
    string? ClientOpId,
    DateTimeOffset Timestamp,
    OperationChanges Changes,
    OperationChanges? Before = null)
{
    /// <param name="withBefore">
    /// Also what the changed items were before, for playing the history back. Items that the operation
    /// added are not in it. Only the log has this; live updates do not need it.
    /// </param>
    public static OperationResponse From(AppliedOperation applied, bool withBefore)
    {
        var operation = applied.Operation;

        // The original changes of an undo are only there for the server.
        var payload = operation.Payload is UndoPayload undo ? undo with { Original = null } : operation.Payload;
        return new OperationResponse(
            operation.Id, operation.MapId, operation.Seq, operation.Type, operation.Actor, payload, operation.Status,
            operation.RunId, operation.ClientOpId, operation.Timestamp, OperationChanges.From(applied.Changes),
            withBefore ? OperationChanges.BeforeOf(applied.Changes) : null);
    }

    public static OperationResponse From(AppliedOperation applied) => From(applied, withBefore: false);
}

/// <summary>
/// The new value of everything the operation changed. An item that is deleted or rejected must be
/// taken off the map; phase and outcome are null when they did not change.
/// </summary>
public sealed record OperationChanges(
    IReadOnlyList<Node> Nodes,
    IReadOnlyList<Edge> Edges,
    IReadOnlyList<ProposedChange> ProposedChanges,
    Phase? Phase,
    Outcome? Outcome)
{
    public static OperationChanges From(ChangeSet changes) => new(
        [.. changes.Nodes.Select(change => change.After)],
        [.. changes.Edges.Select(change => change.After)],
        [.. changes.ProposedChanges.Select(change => change.After)],
        changes.Phase?.After,
        changes.Outcome?.After);

    public static OperationChanges BeforeOf(ChangeSet changes) => new(
        [.. changes.Nodes.Select(change => change.Before).OfType<Node>()],
        [.. changes.Edges.Select(change => change.Before).OfType<Edge>()],
        [.. changes.ProposedChanges.Select(change => change.Before).OfType<ProposedChange>()],
        changes.Phase?.Before,
        changes.Outcome?.Before);
}

public sealed record OperationPageResponse(IReadOnlyList<OperationResponse> Operations, bool HasMore)
{
    public static OperationPageResponse From(OperationPage page) =>
        new([.. page.Operations.Select(applied => OperationResponse.From(applied, withBefore: true))], page.HasMore);
}

/// <summary>The two ends of a link that somebody is drawing.</summary>
public sealed record RelationSuggestionRequest(string FromId, string ToId);
