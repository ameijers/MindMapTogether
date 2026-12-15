using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>
/// The rules for every operation type. Each rule is a pure function from a state to the next state
/// or a rejection, so validating and applying can never disagree.
/// </summary>
internal static partial class OperationRules
{
    public static Step Execute(MapState state, Operation operation)
    {
        if (SuggestionPolicy.Check(operation) is { } rejection)
        {
            return rejection;
        }

        // Proposed nodes and cross-links appear on the map as ghosts. Any other proposal is kept aside.
        var step = operation is { Status: SuggestionStatus.Proposed, Payload: not (AddNodePayload or AddEdgePayload) }
            ? Propose(state, operation)
            : Perform(state, operation, operation.Payload);
        return step.Succeeded ? Tidy(step.State) : step;
    }

    /// <summary>Carries out a payload. For an accepted proposal, the operation is the acceptance.</summary>
    private static Step Perform(MapState state, Operation operation, OperationPayload payload) => payload switch
    {
        AddNodePayload p => AddNode(state, operation, p),
        UpdateNodePayload p => UpdateNode(state, p),
        MoveNodePayload p => MoveNode(state, p),
        SetNodePositionPayload p => SetNodePosition(state, p),
        DeleteNodePayload p => DeleteNode(state, p),
        AddEdgePayload p => AddEdge(state, operation, p),
        DeleteEdgePayload p => DeleteEdge(state, p),
        MergeNodesPayload p => MergeNodes(state, p),
        SetPriorityPayload p => SetPriority(state, p),
        AcceptSuggestionPayload p => AcceptSuggestion(state, operation, p.SuggestionId),
        RejectSuggestionPayload p => RejectSuggestion(state, p.SuggestionId),
        AcceptRunPayload p => AcceptRun(state, operation, p.RunId),
        RejectRunPayload p => RejectRun(state, p.RunId),
        SetPhasePayload p => SetPhase(state, p),
        UpdateOutcomePayload p => UpdateOutcome(state, operation, p),
        SetOutcomeItemPayload p => SetOutcomeItem(state, operation, p),
        RemoveOutcomeItemPayload p => RemoveOutcomeItem(state, operation, p),
        UndoPayload p => UndoRules.Undo(state, operation, p),
        AddNodesPayload p => AddNodes(state, operation, p),
        SetTaskPayload p => SetTask(state, p),
        SetStylePayload p => SetStyle(state, p),
        SetGroupPayload p => SetGroup(state, p),
        DeleteGroupPayload p => DeleteGroup(state, p),
        AddParentPayload p => AddParent(state, p),
        RemoveParentPayload p => RemoveParent(state, p),
        _ => throw new InvalidOperationException($"No rule for payload {payload.GetType().Name}."),
    };

    /// <summary>
    /// Carries out what was proposed. A move into a ghost accepts that ghost too, so that an agent can
    /// suggest a group together with what belongs in it.
    /// </summary>
    private static Step PerformProposal(MapState state, Operation operation, OperationPayload payload) =>
        Perform(
            payload is MoveNodePayload move && state.FindActiveNode(move.NewParentId) is { } parent
                ? AcceptWithAncestors(state, parent)
                : state,
            operation, payload);

    private static Step Propose(MapState state, Operation operation)
    {
        // A proposal that could not be accepted right now is not worth showing.
        var trial = PerformProposal(state, operation, operation.Payload);
        if (!trial.Succeeded)
        {
            return trial.Rejection;
        }

        if (CheckNewId(state, operation.Id) is { } rejection)
        {
            return rejection;
        }

        var change = new ProposedChange(
            operation.Id, operation.Seq, operation.Payload, SuggestionStatus.Proposed,
            operation.Actor, operation.RunId, operation.Timestamp);
        return state with { ProposedChanges = state.ProposedChanges.Add(change.Id, change) };
    }

    /// <summary>Rejects open proposals about items that are no longer on the map (README section 5.3).</summary>
    internal static MapState DiscardOrphanedProposals(MapState state)
    {
        var orphans = state.ProposedChanges.Values.Where(change =>
            change.Status == SuggestionStatus.Proposed && !change.Payload.RefersOnlyToActiveItems(state));

        return state with
        {
            ProposedChanges = state.ProposedChanges.SetItems(orphans.Select(change =>
                KeyValuePair.Create(change.Id, change with { Status = SuggestionStatus.Rejected }))),
        };
    }

    private static Step SetPhase(MapState state, SetPhasePayload payload) =>
        PayloadLimits.CheckDefined<Phase>(payload.Phase) is { } rejection
            ? rejection
            : state with
            {
                Phase = payload.Phase,

                // Somebody has chosen, so another suggestion about the phase is no longer useful.
                ProposedChanges = state.ProposedChanges.SetItems(state.ProposedChanges.Values
                    .Where(change => change is { Status: SuggestionStatus.Proposed, Payload: SetPhasePayload })
                    .Select(change => KeyValuePair.Create(
                        change.Id, change with { Status = SuggestionStatus.Rejected }))),
            };

    private static Rejection? CheckNewId(MapState state, string id)
    {
        if (PayloadLimits.CheckId(id) is { } rejection)
        {
            return rejection;
        }

        return state.Nodes.ContainsKey(id) || state.Edges.ContainsKey(id) || state.ProposedChanges.ContainsKey(id)
            ? new Rejection(RejectionReason.DuplicateId, $"The id '{id}' is already used on this map.")
            : null;
    }

    private static Step NodeNotFound(string id) =>
        Step.Reject(RejectionReason.NodeNotFound, $"Node '{id}' is not on the map.");

    private static Step EdgeNotFound(string id) =>
        Step.Reject(RejectionReason.EdgeNotFound, $"Cross-link '{id}' is not on the map.");

    private static MapState With(this MapState state, Node node) =>
        state with { Nodes = state.Nodes.SetItem(node.Id, node) };

    private static MapState With(this MapState state, IEnumerable<Node> nodes) =>
        state with { Nodes = state.Nodes.SetItems(nodes.Select(node => KeyValuePair.Create(node.Id, node))) };

    private static MapState With(this MapState state, Edge edge) =>
        state with { Edges = state.Edges.SetItem(edge.Id, edge) };

    private static MapState With(this MapState state, IEnumerable<Edge> edges) =>
        state with { Edges = state.Edges.SetItems(edges.Select(edge => KeyValuePair.Create(edge.Id, edge))) };

    private static MapState With(this MapState state, ProposedChange change) =>
        state with { ProposedChanges = state.ProposedChanges.SetItem(change.Id, change) };

    private static IEnumerable<Edge> ActiveEdgesOf(this MapState state, IEnumerable<Node> nodes)
    {
        var ids = nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        return state.Edges.Values.Where(edge =>
            edge.IsActive() && (ids.Contains(edge.FromId) || ids.Contains(edge.ToId)));
    }
}
