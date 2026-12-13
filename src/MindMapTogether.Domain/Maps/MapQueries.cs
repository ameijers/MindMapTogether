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
