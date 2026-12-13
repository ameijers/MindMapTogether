using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

internal static partial class OperationRules
{
    private static Step AddEdge(MapState state, Operation operation, AddEdgePayload payload)
    {
        var rejection = CheckNewId(state, payload.EdgeId) ?? PayloadLimits.CheckDefined<RelationType>(payload.Relation);
        if (rejection is not null)
        {
            return rejection;
        }

        if (payload.FromId == payload.ToId)
        {
            return Step.Reject(RejectionReason.SelfLink, "A node cannot be linked to itself.");
        }

        if (state.FindActiveNode(payload.FromId) is null)
        {
            return NodeNotFound(payload.FromId);
        }

        if (state.FindActiveNode(payload.ToId) is null)
        {
            return NodeNotFound(payload.ToId);
        }

        var edge = new Edge(
            payload.EdgeId, state.MapId, payload.FromId, payload.ToId, payload.Relation,
            operation.Status, operation.Actor, operation.RunId);

        if (edge.Status == SuggestionStatus.Accepted && !HasAcceptedEnds(state, edge))
        {
            return EndIsProposal();
        }

        return FindDuplicate(state, edge) is null
            ? state.With(edge)
            : Step.Reject(RejectionReason.DuplicateEdge, "These nodes already have this cross-link.");
    }

    private static Step DeleteEdge(MapState state, DeleteEdgePayload payload) =>
        state.FindActiveEdge(payload.EdgeId) is { } edge
            ? DiscardOrphanedProposals(state.With(edge with { IsDeleted = true }))
            : EdgeNotFound(payload.EdgeId);

    private static bool HasAcceptedEnds(MapState state, Edge edge) =>
        state.FindActiveNode(edge.FromId) is { Status: SuggestionStatus.Accepted }
        && state.FindActiveNode(edge.ToId) is { Status: SuggestionStatus.Accepted };

    private static Edge? FindDuplicate(MapState state, Edge edge) =>
        state.Edges.Values.FirstOrDefault(other =>
            other.IsActive()
            && other.Id != edge.Id
            && other.FromId == edge.FromId
            && other.ToId == edge.ToId
            && other.Relation == edge.Relation);

    private static Step EndIsProposal() => Step.Reject(
        RejectionReason.DependsOnProposal, "The cross-link connects to a proposal. Accept that node first.");
}
