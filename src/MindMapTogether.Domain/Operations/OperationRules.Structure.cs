using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>Groups of children, and nodes that belong under more than one node.</summary>
internal static partial class OperationRules
{
    private static Step SetGroup(MapState state, SetGroupPayload payload)
    {
        if (state.FindActiveNode(payload.ParentId) is not { } parent)
        {
            return NodeNotFound(payload.ParentId);
        }

        if (PayloadLimits.CheckLabel(payload.Label) is { } rejection)
        {
            return rejection;
        }

        if (string.IsNullOrWhiteSpace(payload.GroupId) || payload.GroupId.Length > PayloadLimits.MaxIdLength
            || !Enum.IsDefined(payload.Color))
        {
            return PayloadLimits.Invalid("A group needs an id and a colour that exists.");
        }

        var memberIds = payload.NodeIds.Distinct(StringComparer.Ordinal).ToList();
        if (memberIds.Count is < 1 or > PayloadLimits.MaxGroupMembers)
        {
            return PayloadLimits.Invalid($"A group has 1 to {PayloadLimits.MaxGroupMembers} nodes.");
        }

        foreach (var id in memberIds)
        {
            if (state.FindActiveNode(id) is not { } member)
            {
                return NodeNotFound(id);
            }

            if (member.ParentId != parent.Id)
            {
                return PayloadLimits.Invalid("All nodes of a group must be directly below the same node.");
            }

            if (member.Status != SuggestionStatus.Accepted)
            {
                return StillProposed(member);
            }
        }

        // An id names one group on the whole map.
        if (state.Nodes.Values.Any(node => node.Id != parent.Id
                && node.GroupsOf().Any(group => group.Id == payload.GroupId)))
        {
            return PayloadLimits.Invalid("Another node already has a group with this id.");
        }

        var group = new NodeGroup(payload.GroupId, payload.Label.Trim(), payload.Color, memberIds);
        var members = memberIds.ToHashSet(StringComparer.Ordinal);
        var groups = parent.GroupsOf()
            .Select(other => other.Id == group.Id
                ? group
                : other with { NodeIds = [.. other.NodeIds.Where(id => !members.Contains(id))] })
            .ToList();
        if (groups.All(other => other.Id != group.Id))
        {
            groups.Add(group);
        }

        return state.With(parent with { Groups = groups });
    }

    private static Step DeleteGroup(MapState state, DeleteGroupPayload payload)
    {
        if (state.FindActiveNode(payload.ParentId) is not { } parent)
        {
            return NodeNotFound(payload.ParentId);
        }

        var groups = parent.GroupsOf();
        if (groups.All(group => group.Id != payload.GroupId))
        {
            return PayloadLimits.Invalid("This node has no such group.");
        }

        return state.With(parent with { Groups = NullIfEmpty([.. groups.Where(group => group.Id != payload.GroupId)]) });
    }

    private static Step AddParent(MapState state, AddParentPayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        if (node.Id == state.RootNodeId)
        {
            return RootIsProtected();
        }

        if (state.FindActiveNode(payload.ParentId) is not { } parent)
        {
            return NodeNotFound(payload.ParentId);
        }

        if (node.Status != SuggestionStatus.Accepted)
        {
            return StillProposed(node);
        }

        if (parent.Status != SuggestionStatus.Accepted)
        {
            return StillProposed(parent);
        }

        var extras = node.ExtraParentsOf();
        if (parent.Id == node.ParentId || extras.Contains(parent.Id))
        {
            return PayloadLimits.Invalid("The node is already below this node.");
        }

        if (extras.Count >= PayloadLimits.MaxExtraParents)
        {
            return PayloadLimits.Invalid(
                $"A node can be below at most {PayloadLimits.MaxExtraParents} other nodes besides its own place.");
        }

        if (state.IsAtOrBelow(parent.Id, node.Id))
        {
            return Step.Reject(RejectionReason.WouldCreateCycle, "A node cannot go below its own branch.");
        }

        return state.With(node with { ExtraParentIds = [.. extras, parent.Id] });
    }

    private static Step RemoveParent(MapState state, RemoveParentPayload payload)
    {
        if (state.FindActiveNode(payload.NodeId) is not { } node)
        {
            return NodeNotFound(payload.NodeId);
        }

        var extras = node.ExtraParentsOf();
        if (!extras.Contains(payload.ParentId))
        {
            return PayloadLimits.Invalid("The node is not below this node as well.");
        }

        return state.With(node with { ExtraParentIds = NullIfEmpty([.. extras.Where(id => id != payload.ParentId)]) });
    }

    /// <summary>
    /// The nodes of a branch that is being deleted that also belong somewhere outside it. They move to
    /// their first such extra parent, with everything below them, instead of being deleted.
    /// </summary>
    private static MapState Reroute(MapState state, Node deleted, ref IReadOnlyList<Node> branch)
    {
        var doomed = branch.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var rescued = true;
        while (rescued)
        {
            rescued = false;
            foreach (var node in branch.Where(node => node.Id != deleted.Id && doomed.Contains(node.Id)))
            {
                var current = state.Nodes[node.Id];
                if (current.ExtraParentsOf().FirstOrDefault(id => !doomed.Contains(id)
                        && state.FindActiveNode(id) is not null) is not { } newHome)
                {
                    continue;
                }

                var order = state.ChildrenOf(newHome).Select(child => child.Order).DefaultIfEmpty(-OrderGap).Max()
                    + OrderGap;
                state = state.With(current with
                {
                    ParentId = newHome,
                    Order = order,
                    ExtraParentIds = NullIfEmpty([.. current.ExtraParentsOf().Where(id => id != newHome)]),
                });
                doomed.ExceptWith(state.BranchOf(state.Nodes[node.Id]).Select(item => item.Id));
                rescued = true;
            }
        }

        branch = [.. branch.Where(node => doomed.Contains(node.Id))];
        return state;
    }

    /// <summary>
    /// Keeps groups and extra parents in line with the tree after any change: members that moved away
    /// or are gone leave their group, empty groups go, and an extra parent that is gone, became the home
    /// parent or would make a loop is dropped. Only active nodes are tidied, so that an undo still has
    /// what a deleted node had.
    /// </summary>
    private static MapState Tidy(MapState state)
    {
        foreach (var node in state.Nodes.Values
                     .Where(node => node.IsActive() && (node.ExtraParentIds is not null || node.Groups is not null))
                     .OrderBy(node => node.Id, StringComparer.Ordinal)
                     .ToList())
        {
            var current = state.Nodes[node.Id];
            var tidied = current with
            {
                ExtraParentIds = TidyExtraParents(state, current),
                Groups = TidyGroups(state, current),
            };
            if (!SameList(tidied.ExtraParentIds, current.ExtraParentIds) || !SameList(tidied.Groups, current.Groups))
            {
                state = state.With(tidied);
            }
        }

        return state;
    }

    private static IReadOnlyList<string>? TidyExtraParents(MapState state, Node node)
    {
        var kept = new List<string>();
        foreach (var id in node.ExtraParentsOf())
        {
            if (kept.Count >= PayloadLimits.MaxExtraParents || id == node.Id || id == node.ParentId || kept.Contains(id)
                || state.FindActiveNode(id) is null)
            {
                continue;
            }

            // Checked against what is kept so far, so that the outcome does not depend on luck.
            var trial = state.With(node with { ExtraParentIds = kept });
            if (!trial.IsAtOrBelow(id, node.Id))
            {
                kept.Add(id);
            }
        }

        return NullIfEmpty(kept);
    }

    private static IReadOnlyList<NodeGroup>? TidyGroups(MapState state, Node node)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<NodeGroup>();
        foreach (var group in node.GroupsOf())
        {
            List<string> members = [.. group.NodeIds.Where(id =>
                state.FindActiveNode(id) is { Status: SuggestionStatus.Accepted } member
                && member.ParentId == node.Id && taken.Add(id))];
            if (members.Count > 0)
            {
                groups.Add(members.SequenceEqual(group.NodeIds) ? group : group with { NodeIds = members });
            }
        }

        return NullIfEmpty(groups);
    }

    private static bool SameList<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right) =>
        left is null ? right is null : right is not null && left.SequenceEqual(right);

    private static IReadOnlyList<T>? NullIfEmpty<T>(IReadOnlyList<T> items) => items.Count == 0 ? null : items;
}
