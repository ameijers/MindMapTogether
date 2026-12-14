using System.Collections.Immutable;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>An item before and after an operation.</summary>
/// <param name="Before">Null when the operation added the item.</param>
public sealed record ItemChange<T>(T? Before, T After)
    where T : class;

public sealed record PhaseChange(Phase Before, Phase After);

/// <summary>Everything one operation changed. Used for undo.</summary>
public sealed record ChangeSet(
    IReadOnlyList<ItemChange<Node>> Nodes,
    IReadOnlyList<ItemChange<Edge>> Edges,
    IReadOnlyList<ItemChange<ProposedChange>> ProposedChanges,
    PhaseChange? Phase,
    ItemChange<Outcome>? Outcome)
{
    public static ChangeSet Between(MapState before, MapState after) => new(
        Compare(before.Nodes, after.Nodes),
        Compare(before.Edges, after.Edges),
        Compare(before.ProposedChanges, after.ProposedChanges),
        before.Phase == after.Phase ? null : new PhaseChange(before.Phase, after.Phase),
        ReferenceEquals(before.Outcome, after.Outcome) ? null : new ItemChange<Outcome>(before.Outcome, after.Outcome));

    /// <summary>
    /// How many open proposals became pointless because of this operation, for example because their
    /// node was deleted. Not counted: those that somebody turned down, and a phase that was not chosen.
    /// </summary>
    public int CountDiscardedProposals(OperationPayload payload) =>
        payload is RejectSuggestionPayload or RejectRunPayload
            ? 0
            : ProposedChanges.Count(change =>
                change is
                {
                    Before.Status: SuggestionStatus.Proposed,
                    After: { Status: SuggestionStatus.Rejected, Payload: not SetPhasePayload },
                });

    // Items are never removed from a state, only marked, so looking at the new state is enough.
    private static IReadOnlyList<ItemChange<T>> Compare<T>(
        ImmutableDictionary<string, T> before, ImmutableDictionary<string, T> after)
        where T : class =>
        [.. after
            .Where(item => !ReferenceEquals(before.GetValueOrDefault(item.Key), item.Value))
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new ItemChange<T>(before.GetValueOrDefault(item.Key), item.Value))];
}
