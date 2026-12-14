using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

internal static partial class OperationRules
{
    private static Step AcceptSuggestion(MapState state, Operation operation, string id)
    {
        if (CheckIsProposed(state, id) is { } rejection)
        {
            return rejection;
        }

        if (state.Nodes.TryGetValue(id, out var node))
        {
            return AcceptWithAncestors(state, node);
        }

        if (state.Edges.TryGetValue(id, out var edge))
        {
            return HasAcceptedEnds(state, edge)
                ? state.With(edge with { Status = SuggestionStatus.Accepted })
                : EndIsProposal();
        }

        // Mark it as accepted first, so that it is not discarded by its own effect (such as a deletion).
        var change = state.ProposedChanges[id];
        var step = PerformProposal(
            state.With(change with { Status = SuggestionStatus.Accepted }), operation, change.Payload);
        return step.Succeeded
            ? step
            : Step.Reject(
                RejectionReason.SuggestionOutdated, $"This proposal no longer fits the map. {step.Rejection.Message}");
    }

    /// <summary>Ancestors too: an accepted node cannot hang from a ghost.</summary>
    private static MapState AcceptWithAncestors(MapState state, Node node) =>
        state.With(state.AncestorsOf(node)
            .Prepend(node)
            .Where(item => item.Status == SuggestionStatus.Proposed)
            .Select(item => item with { Status = SuggestionStatus.Accepted }));

    private static Step RejectSuggestion(MapState state, string id)
    {
        if (CheckIsProposed(state, id) is { } rejection)
        {
            return rejection;
        }

        if (state.Nodes.TryGetValue(id, out var node))
        {
            // Everything below a ghost is a ghost as well, so the whole branch goes.
            var branch = state.BranchOf(node);
            return DiscardOrphanedProposals(state
                .With(branch.Select(item => item with { Status = SuggestionStatus.Rejected }))
                .With(state.ActiveEdgesOf(branch).Select(item => item with { Status = SuggestionStatus.Rejected })));
        }

        if (state.Edges.TryGetValue(id, out var edge))
        {
            return DiscardOrphanedProposals(state.With(edge with { Status = SuggestionStatus.Rejected }));
        }

        return state.With(state.ProposedChanges[id] with { Status = SuggestionStatus.Rejected });
    }

    /// <summary>Accepts what still fits. Proposals that no longer fit stay open for review.</summary>
    private static Step AcceptRun(MapState state, Operation operation, string runId)
    {
        var pending = PendingOf(state, runId);
        if (pending.Count == 0)
        {
            return NothingPending(runId);
        }

        var current = state;
        foreach (var id in pending)
        {
            // Accepting one item can settle another, so a rejection here is not an error.
            if (AcceptSuggestion(current, operation, id) is { Succeeded: true } step)
            {
                current = step.State;
            }
        }

        return ReferenceEquals(current, state)
            ? Step.Reject(RejectionReason.SuggestionOutdated, "No proposal of this run fits the map any more.")
            : current;
    }

    private static Step RejectRun(MapState state, string runId)
    {
        var pending = PendingOf(state, runId);
        if (pending.Count == 0)
        {
            return NothingPending(runId);
        }

        // Rejecting a branch settles the items below it, so some are already done when we get there.
        return pending.Aggregate(state, (current, id) =>
            RejectSuggestion(current, id) is { Succeeded: true } step ? step.State : current);
    }

    /// <summary>
    /// Open proposals of a run: nodes before links, links before changes, changes in order. Without a
    /// change of phase: that is a decision of its own, and not something to accept along with the rest.
    /// </summary>
    private static List<string> PendingOf(MapState state, string runId) =>
    [
        .. state.Nodes.Values
            .Where(node => node.RunId == runId && node is { Status: SuggestionStatus.Proposed, IsDeleted: false })
            .Select(node => node.Id)
            .Order(StringComparer.Ordinal),
        .. state.Edges.Values
            .Where(edge => edge.RunId == runId && edge is { Status: SuggestionStatus.Proposed, IsDeleted: false })
            .Select(edge => edge.Id)
            .Order(StringComparer.Ordinal),
        .. state.ProposedChanges.Values
            .Where(change => change.RunId == runId
                && change is { Status: SuggestionStatus.Proposed, Payload: not SetPhasePayload })
            .OrderBy(change => change.Seq)
            .Select(change => change.Id),
    ];

    private static Rejection? CheckIsProposed(MapState state, string id)
    {
        SuggestionStatus? status = null;
        if (state.Nodes.TryGetValue(id, out var node))
        {
            status = node.IsDeleted ? null : node.Status;
        }
        else if (state.Edges.TryGetValue(id, out var edge))
        {
            status = edge.IsDeleted ? null : edge.Status;
        }
        else if (state.ProposedChanges.TryGetValue(id, out var change))
        {
            status = change.Status;
        }

        return status switch
        {
            SuggestionStatus.Proposed => null,
            null => new Rejection(RejectionReason.SuggestionNotFound, $"Suggestion '{id}' is not on the map."),
            _ => new Rejection(RejectionReason.NotProposed, $"'{id}' is not an open proposal."),
        };
    }

    private static Step NothingPending(string runId) =>
        Step.Reject(RejectionReason.NothingPending, $"Run '{runId}' has no open proposals.");
}
