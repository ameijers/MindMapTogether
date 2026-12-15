using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Domain.Operations;

/// <summary>
/// "Humans decide, agents propose." Decides whether an operation changes the map or adds a suggestion.
/// Agents change things directly in two cases only: they maintain the outcome, and an autopilot run
/// may accept low-risk new nodes if the human who started it chose that policy.
/// </summary>
public static class SuggestionPolicy
{
    public static SuggestionStatus Decide(MapState state, Actor actor, OperationPayload payload, AgentRun? run)
    {
        if (actor.Kind != ActorKind.Agent || payload is UpdateOutcomePayload)
        {
            return SuggestionStatus.Accepted;
        }

        return payload is AddNodePayload addNode
            && IsLowRisk(addNode)
            && run is { Mode: RunMode.Autopilot, Policy: AcceptancePolicy.AutoAcceptLowRisk, Status: RunStatus.Running }
            && state.FindActiveNode(addNode.ParentId) is { Status: SuggestionStatus.Accepted }
                ? SuggestionStatus.Accepted
                : SuggestionStatus.Proposed;
    }

    /// <summary>
    /// Second check when the operation is applied. It cannot see the run's policy, but it stops
    /// every direct change that no policy could allow.
    /// </summary>
    internal static Rejection? Check(Operation operation)
    {
        if (operation.Actor.Kind != ActorKind.Human && IsHumanOnly(operation.Payload))
        {
            return new Rejection(RejectionReason.ActorNotAllowed, $"Only humans can do {operation.Type}.");
        }

        if (operation.Actor.Kind != ActorKind.Agent || operation.Payload is UpdateOutcomePayload)
        {
            return operation.Status == SuggestionStatus.Accepted
                ? null
                : new Rejection(RejectionReason.InvalidPayload, $"{operation.Type} by this actor cannot be a proposal.");
        }

        return operation.Status switch
        {
            SuggestionStatus.Proposed => null,
            SuggestionStatus.Accepted when operation is { RunId: not null, Payload: AddNodePayload addNode }
                && IsLowRisk(addNode) => null,
            _ => new Rejection(RejectionReason.MustBeProposed, $"Agents can only propose {operation.Type}."),
        };
    }

    private static bool IsLowRisk(AddNodePayload payload) =>
        payload.NodeType is NodeType.Idea or NodeType.Question or NodeType.Risk or NodeType.Evidence;

    private static bool IsHumanOnly(OperationPayload payload) =>
        payload is SetNodePositionPayload
            or AcceptSuggestionPayload
            or RejectSuggestionPayload
            or AcceptRunPayload
            or RejectRunPayload
            or SetOutcomeItemPayload
            or RemoveOutcomeItemPayload
            or UndoPayload
            or AddNodesPayload
            or SetTaskPayload
            or SetStylePayload
            or SetGroupPayload
            or DeleteGroupPayload
            or AddParentPayload
            or RemoveParentPayload;
}
