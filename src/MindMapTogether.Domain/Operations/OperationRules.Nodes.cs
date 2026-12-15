using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

internal static partial class OperationRules
{
    /// <summary>Space between siblings, so that most inserts change only the inserted node.</summary>
    private const int OrderGap = 1024;

    private static Step AddNode(MapState state, Operation operation, AddNodePayload payload)
    {
        var rejection = CheckNewId(state, payload.NodeId)
            ?? PayloadLimits.CheckLabel(payload.Label)
            ?? CheckNodeFields(payload.Body, payload.NodeType, payload.Sources, payload.Tags)
            ?? PayloadLimits.CheckDefined(payload.Priority);
        if (rejection is not null)
        {
            return rejection;
        }

        if (state.FindActiveNode(payload.ParentId) is not { } parent)
        {
            return NodeNotFound(payload.ParentId);
        }

        if (operation.Status == SuggestionStatus.Accepted && parent.Status == SuggestionStatus.Proposed)
        {
            return StillProposed(parent);
        }

        var (next, order) = MakeRoom(state, parent.Id, payload.BeforeNodeId, movingNodeId: null);
        return next.With(new Node(
            payload.NodeId, state.MapId, parent.Id, payload.Label.Trim(), NormalizeBody(payload.Body),
            payload.NodeType, operation.Status, operation.Actor, payload.Sources ?? [], payload.Priority,
            ManualPosition: null, order, payload.Tags ?? [], operation.RunId));
    }

    /// <summary>Adds the nodes one by one, as AddNode would; when one of them cannot be added, none is.</summary>
    private static Step AddNodes(MapState state, Operation operation, AddNodesPayload payload)
    {
        if (payload.Nodes is not { Count: > 0 and <= PayloadLimits.MaxNewNodes } nodes)
        {
            return PayloadLimits.Invalid($"A list must have 1 to {PayloadLimits.MaxNewNodes} nodes.");
        }

        var next = state;
        foreach (var node in nodes)
        {
            if (node is null)
            {
                return PayloadLimits.Invalid("A node in the list is missing.");
            }

            var isTop = node.ParentId is null;
            var step = AddNode(next, operation, new AddNodePayload(
                node.NodeId, node.ParentId ?? payload.ParentId, node.Label, node.NodeType,
                BeforeNodeId: isTop ? payload.BeforeNodeId : null));
            if (!step.Succeeded)
            {
                return step;
            }

            // Only the list itself: a node may not hang below a node that was already on the map.
            if (!isTop && !nodes.Any(other => other.NodeId == node.ParentId))
            {
                return PayloadLimits.Invalid("A node in the list must be below the list or below a node in it.");
            }

            next = step.State;
        }

        return next;
    }

    private static Step SetTask(MapState state, SetTaskPayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        if (node.Type != NodeType.Action)
        {
            return PayloadLimits.Invalid("Only an action can have a task.");
        }

        var owner = string.IsNullOrWhiteSpace(payload.Task?.Owner) ? null : payload.Task.Owner.Trim();
        if (owner is not null && PayloadLimits.CheckLabel(owner) is { } rejection)
        {
            return rejection;
        }

        var task = payload.Task is null ? null : payload.Task with { Owner = owner };
        return state.With(node with { Task = task is { IsEmpty: true } ? null : task });
    }

    private static Step SetStyle(MapState state, SetStylePayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        var style = payload.Style;
        if (style is not null && !(IsKnown(style.Color) && IsKnown(style.Icon) && IsKnown(style.Shape)))
        {
            return PayloadLimits.Invalid("This colour, icon or shape does not exist.");
        }

        return state.With(node with { Style = style is { IsEmpty: true } ? null : style });
    }

    private static bool IsKnown<T>(T? value) where T : struct, Enum => value is not { } known || Enum.IsDefined(known);

    private static Step UpdateNode(MapState state, UpdateNodePayload payload)
    {
        if (payload is { Label: null, Body: null, NodeType: null, Sources: null, Tags: null })
        {
            return PayloadLimits.Invalid("There is nothing to update.");
        }

        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        var rejection = (payload.Label is null ? null : PayloadLimits.CheckLabel(payload.Label))
            ?? CheckNodeFields(payload.Body, payload.NodeType, payload.Sources, payload.Tags);
        if (rejection is not null)
        {
            return rejection;
        }

        return state.With(node with
        {
            Label = payload.Label?.Trim() ?? node.Label,
            Body = payload.Body is null ? node.Body : NormalizeBody(payload.Body),
            Type = payload.NodeType ?? node.Type,
            Sources = payload.Sources ?? node.Sources,
            Tags = payload.Tags ?? node.Tags,
        });
    }

    private static Step MoveNode(MapState state, MoveNodePayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        if (node.Id == state.RootNodeId)
        {
            return RootIsProtected();
        }

        if (state.FindActiveNode(payload.NewParentId) is not { } parent)
        {
            return NodeNotFound(payload.NewParentId);
        }

        // Also through extra parents: the map has no loops in any way.
        if (state.IsAtOrBelow(parent.Id, node.Id))
        {
            return Step.Reject(RejectionReason.WouldCreateCycle, "A node cannot be moved into its own branch.");
        }

        if (node.Status == SuggestionStatus.Accepted && parent.Status == SuggestionStatus.Proposed)
        {
            return StillProposed(parent);
        }

        // Moving it to one of its extra parents makes that its home.
        var (next, order) = MakeRoom(state, parent.Id, payload.BeforeNodeId, node.Id);
        var extras = node.ExtraParentsOf();
        return next.With(next.Nodes[node.Id] with
        {
            ParentId = parent.Id,
            Order = order,
            ExtraParentIds = extras.Contains(parent.Id) ? NullIfEmpty([.. extras.Where(id => id != parent.Id)]) : node.ExtraParentIds,
        });
    }

    private static Step SetNodePosition(MapState state, SetNodePositionPayload payload)
    {
        if (payload.Position is { } position && !(double.IsFinite(position.X) && double.IsFinite(position.Y)))
        {
            return PayloadLimits.Invalid("A position must consist of two finite numbers.");
        }

        return state.FindActiveNode(payload.NodeId) is { } node
            ? state.With(node with { ManualPosition = payload.Position })
            : NodeNotFound(payload.NodeId);
    }

    private static Step SetPriority(MapState state, SetPriorityPayload payload)
    {
        if (PayloadLimits.CheckDefined(payload.Priority) is { } rejection)
        {
            return rejection;
        }

        return state.FindActiveNode(payload.NodeId) is { } node
            ? state.With(node with { Priority = payload.Priority })
            : NodeNotFound(payload.NodeId);
    }

    private static Step DeleteNode(MapState state, DeleteNodePayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        if (node.Id == state.RootNodeId)
        {
            return RootIsProtected();
        }

        // What also belongs somewhere else moves there instead of going with the branch.
        var branch = state.BranchOf(node);
        state = Reroute(state, node, ref branch);
        return DiscardOrphanedProposals(state
            .With(branch.Select(item => item with { IsDeleted = true }))
            .With(state.ActiveEdgesOf(branch).Select(edge => edge with { IsDeleted = true })));
    }

    /// <summary>Finds the order for a node placed before a sibling, or last when that sibling is not there.</summary>
    private static (MapState State, int Order) MakeRoom(
        MapState state, string parentId, string? beforeNodeId, string? movingNodeId)
    {
        var siblings = state.ChildrenOf(parentId).Where(node => node.Id != movingNodeId).ToList();
        if (siblings.Count == 0)
        {
            return (state, 0);
        }

        var index = siblings.FindIndex(node => node.Id == beforeNodeId);
        if (index < 0)
        {
            return (state, siblings[^1].Order + OrderGap);
        }

        if (index == 0)
        {
            return (state, siblings[0].Order - OrderGap);
        }

        var previous = siblings[index - 1].Order;
        var next = siblings[index].Order;
        if (next - previous > 1)
        {
            return (state, previous + ((next - previous) / 2));
        }

        // No space left: spread the siblings out again and leave a place open.
        var spread = siblings.Select((node, i) => node with { Order = (i < index ? i : i + 1) * OrderGap });
        return (state.With(spread), index * OrderGap);
    }

    private static Rejection? CheckNodeFields(
        string? body, NodeType? type, IReadOnlyList<SourceRef>? sources, IReadOnlyList<string>? tags) =>
        PayloadLimits.CheckText(body)
        ?? PayloadLimits.CheckDefined(type)
        ?? PayloadLimits.CheckCount(sources)
        ?? PayloadLimits.CheckCount(tags)
        ?? tags?.Select(PayloadLimits.CheckLabel).FirstOrDefault(rejection => rejection is not null);

    private static string? NormalizeBody(string? body) => string.IsNullOrWhiteSpace(body) ? null : body;

    private static Step RootIsProtected() =>
        Step.Reject(RejectionReason.RootNodeProtected, "The central topic cannot be moved, merged or deleted.");

    private static Step StillProposed(Node node) => Step.Reject(
        RejectionReason.DependsOnProposal, $"'{node.Label}' is still a proposal. Accept it first.");
}
