using System.Collections.Immutable;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Maps;

/// <summary>
/// Everything on a map at one version. Immutable: <see cref="Apply"/> is the only way to get to the
/// next version, and replaying the same operations always gives the same state.
/// </summary>
public sealed record MapState
{
    public required string TenantId { get; init; }

    public required string MapId { get; init; }

    public required string RootNodeId { get; init; }

    /// <summary>Sequence number of the last applied operation.</summary>
    public required long Version { get; init; }

    public required Phase Phase { get; init; }

    /// <summary>All nodes by id, including rejected and deleted ones.</summary>
    public required ImmutableDictionary<string, Node> Nodes { get; init; }

    /// <summary>All cross-links by id, including rejected and deleted ones.</summary>
    public required ImmutableDictionary<string, Edge> Edges { get; init; }

    /// <summary>Proposals to change existing items, by id, including settled ones.</summary>
    public required ImmutableDictionary<string, ProposedChange> ProposedChanges { get; init; }

    public required Outcome Outcome { get; init; }

    /// <summary>Creates version 0 of a map: the central topic and nothing else.</summary>
    public static MapState Create(
        string tenantId, string mapId, string rootNodeId, string title, Actor createdBy, DateTimeOffset timestamp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootNodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var root = new Node(
            rootNodeId, mapId, ParentId: null, title.Trim(), Body: null, NodeType.Idea, SuggestionStatus.Accepted,
            createdBy, Sources: [], Priority: null, ManualPosition: null, Order: 0, Tags: [], RunId: null);

        return new MapState
        {
            TenantId = tenantId,
            MapId = mapId,
            RootNodeId = rootNodeId,
            Version = 0,
            Phase = Phase.Seed,
            Nodes = ImmutableDictionary<string, Node>.Empty.Add(rootNodeId, root),
            Edges = ImmutableDictionary<string, Edge>.Empty,
            ProposedChanges = ImmutableDictionary<string, ProposedChange>.Empty,
            Outcome = Outcome.Empty(mapId, timestamp),
        };
    }

    /// <summary>
    /// Validates and applies one operation. This state is not changed. A broken rule gives a typed
    /// rejection; an operation for another map or out of sequence is a bug in the caller and throws.
    /// </summary>
    public OperationResult Apply(Operation operation)
    {
        if (operation.TenantId != TenantId || operation.MapId != MapId)
        {
            throw new ArgumentException("The operation belongs to another map.", nameof(operation));
        }

        if (operation.Seq != Version + 1)
        {
            throw new ArgumentException(
                $"Expected sequence number {Version + 1} but got {operation.Seq}.", nameof(operation));
        }

        var step = OperationRules.Execute(this, operation);
        if (!step.Succeeded)
        {
            return new OperationResult.Rejected(step.Rejection);
        }

        var next = step.State with { Version = operation.Seq };
        return new OperationResult.Applied(next, ChangeSet.Between(this, next));
    }
}
