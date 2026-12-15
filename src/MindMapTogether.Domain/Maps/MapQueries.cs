namespace MindMapTogether.Domain.Maps;

/// <summary>Read helpers. "Active" means visible on the map: not deleted and not rejected.</summary>
public static class MapQueries
{
    public static bool IsActive(this Node node) => !node.IsDeleted && node.Status != SuggestionStatus.Rejected;

    public static bool IsActive(this Edge edge) => !edge.IsDeleted && edge.Status != SuggestionStatus.Rejected;

    public static Node? FindActiveNode(this MapState state, string id) =>
        state.Nodes.TryGetValue(id, out var node) && node.IsActive() ? node : null;

    public static Edge? FindActiveEdge(this MapState state, string id) =>
        state.Edges.TryGetValue(id, out var edge) && edge.IsActive() ? edge : null;

    /// <summary>Active children in display order.</summary>
    public static IReadOnlyList<Node> ChildrenOf(this MapState state, string parentId) =>
        [.. state.Nodes.Values
            .Where(node => node.IsActive() && node.ParentId == parentId)
            .OrderBy(node => node.Order)
            .ThenBy(node => node.Id, StringComparer.Ordinal)];

    public static IReadOnlyList<string> ExtraParentsOf(this Node node) => node.ExtraParentIds ?? [];

    public static IReadOnlyList<NodeGroup> GroupsOf(this Node node) => node.Groups ?? [];

    /// <summary>The group a node is in, among the groups of its home parent; null when it is in none.</summary>
    public static NodeGroup? GroupOf(this MapState state, Node node) =>
        node.ParentId is { } parentId && state.Nodes.TryGetValue(parentId, out var parent)
            ? parent.GroupsOf().FirstOrDefault(group => group.NodeIds.Contains(node.Id))
            : null;

    /// <summary>Whether <paramref name="parentId"/> may become an extra parent of the node, as AddParent checks.</summary>
    public static bool CanAddParent(this MapState state, string nodeId, string parentId) =>
        nodeId != state.RootNodeId
        && state.FindActiveNode(nodeId) is { Status: SuggestionStatus.Accepted } node
        && state.FindActiveNode(parentId) is { Status: SuggestionStatus.Accepted } parent
        && parent.Id != node.ParentId
        && !node.ExtraParentsOf().Contains(parent.Id)
        && node.ExtraParentsOf().Count < Operations.PayloadLimits.MaxExtraParents
        && !state.IsAtOrBelow(parent.Id, node.Id);

    /// <summary>
    /// Whether a node is the given node or somewhere below it, through home parents and extra parents
    /// alike. Used to keep the map free of loops.
    /// </summary>
    public static bool IsAtOrBelow(this MapState state, string nodeId, string ancestorId)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([nodeId]);
        while (queue.TryDequeue(out var id))
        {
            if (id == ancestorId)
            {
                return true;
            }

            if (seen.Add(id) && state.Nodes.TryGetValue(id, out var node) && node.IsActive())
            {
                foreach (var parentId in node.ParentIdsOf())
                {
                    queue.Enqueue(parentId);
                }
            }
        }

        return false;
    }

    /// <summary>The home parent first, then the extra parents.</summary>
    public static IEnumerable<string> ParentIdsOf(this Node node) =>
        node.ParentId is { } home ? [home, .. node.ExtraParentsOf()] : node.ExtraParentsOf();

    /// <summary>Ancestors from the direct parent up to the root.</summary>
    public static IEnumerable<Node> AncestorsOf(this MapState state, Node node)
    {
        var current = node;
        while (current.ParentId is { } parentId)
        {
            current = state.Nodes[parentId];
            yield return current;
        }
    }

    /// <summary>The node itself and everything active below it.</summary>
    public static IReadOnlyList<Node> BranchOf(this MapState state, Node node)
    {
        var childrenByParent = state.Nodes.Values
            .Where(candidate => candidate.IsActive() && candidate.ParentId is not null)
            .ToLookup(candidate => candidate.ParentId, StringComparer.Ordinal);

        var branch = new List<Node> { node };
        for (var i = 0; i < branch.Count; i++)
        {
            branch.AddRange(childrenByParent[branch[i].Id]);
        }

        return branch;
    }
}
