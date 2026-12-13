using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Infrastructure.Cosmos;

/// <summary>
/// Splits the items of a map over a fixed number of documents. A single document would reach the
/// 2 MB limit of Cosmos DB, and would have to be written completely for every small change.
/// </summary>
internal static class SnapshotParts
{
    /// <summary>Part of the storage format: changing this number makes existing maps unreadable.</summary>
    public const int Count = 32;

    /// <summary>The part an item belongs to. Must never change, so it does not use GetHashCode.</summary>
    public static int NumberOf(string itemId) => SHA256.HashData(Encoding.UTF8.GetBytes(itemId))[0] % Count;

    /// <summary>The parts with items that this operation changed.</summary>
    public static IReadOnlyList<int> ChangedBy(ChangeSet changes) =>
        [.. changes.Nodes.Select(change => change.After.Id)
            .Concat(changes.Edges.Select(change => change.After.Id))
            .Concat(changes.ProposedChanges.Select(change => change.After.Id))
            .Select(NumberOf)
            .Distinct()
            .Order()];

    /// <summary>All parts of a state that have something in them.</summary>
    public static IReadOnlyList<int> UsedBy(MapState state) =>
        [.. state.Nodes.Keys.Concat(state.Edges.Keys).Concat(state.ProposedChanges.Keys)
            .Select(NumberOf)
            .Distinct()
            .Order()];

    public static IReadOnlyList<SnapshotPartDocument> Create(MapState state, IReadOnlyList<int> numbers)
    {
        var nodes = state.Nodes.Values.ToLookup(node => NumberOf(node.Id));
        var edges = state.Edges.Values.ToLookup(edge => NumberOf(edge.Id));
        var changes = state.ProposedChanges.Values.ToLookup(change => NumberOf(change.Id));

        return [.. numbers.Select(number => new SnapshotPartDocument(
            SnapshotPartDocument.DocumentId(number), state.TenantId, state.MapId, SnapshotPartDocument.TypeName,
            number, state.Version, [.. nodes[number]], [.. edges[number]], [.. changes[number]]))];
    }

    public static SnapshotHeaderDocument CreateHeader(MapState state, IReadOnlyDictionary<int, long> partVersions) =>
        new(
            SnapshotHeaderDocument.DocumentId, state.TenantId, state.MapId, SnapshotHeaderDocument.TypeName,
            state.Version, state.RootNodeId, state.Phase, state.Outcome, partVersions);

    /// <summary>
    /// Puts a state together again. Returns null when the documents are not from the same moment,
    /// because somebody saved an operation while they were being read.
    /// </summary>
    public static MapState? Combine(SnapshotHeaderDocument header, IReadOnlyCollection<SnapshotPartDocument> parts)
    {
        var isComplete = parts.Count == header.PartVersions.Count
            && parts.All(part => header.PartVersions.TryGetValue(part.Number, out var version)
                && version == part.Version);

        return !isComplete
            ? null
            : new MapState
            {
                TenantId = header.TenantId,
                MapId = header.MapId,
                RootNodeId = header.RootNodeId,
                Version = header.Version,
                Phase = header.Phase,
                Nodes = parts.SelectMany(part => part.Nodes).ToImmutableDictionary(node => node.Id),
                Edges = parts.SelectMany(part => part.Edges).ToImmutableDictionary(edge => edge.Id),
                ProposedChanges = parts.SelectMany(part => part.ProposedChanges)
                    .ToImmutableDictionary(change => change.Id),
                Outcome = header.Outcome,
            };
    }
}
