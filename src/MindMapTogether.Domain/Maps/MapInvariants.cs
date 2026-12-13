namespace MindMapTogether.Domain.Maps;

/// <summary>What must be true for every map at every version.</summary>
public static class MapInvariants
{
    /// <summary>Returns a description of every broken invariant; empty for a valid map.</summary>
    public static IReadOnlyList<string> FindViolations(MapState state)
    {
        var violations = new List<string>();

        if (state.FindActiveNode(state.RootNodeId) is not { ParentId: null, Status: SuggestionStatus.Accepted })
        {
            violations.Add("The root node must exist, be accepted and have no parent.");
        }

        foreach (var node in state.Nodes.Values.Where(node => node.IsActive() && node.Id != state.RootNodeId))
        {
            CheckNode(state, node, violations);
        }

        var links = new HashSet<(string, string, RelationType)>();
        foreach (var edge in state.Edges.Values.Where(edge => edge.IsActive()))
        {
            CheckEdge(state, edge, violations);
            if (!links.Add((edge.FromId, edge.ToId, edge.Relation)))
            {
                violations.Add($"Cross-link '{edge.Id}' is a duplicate.");
            }
        }

        foreach (var change in state.ProposedChanges.Values)
        {
            if (change.Status == SuggestionStatus.Proposed && !change.Payload.RefersOnlyToActiveItems(state))
            {
                violations.Add($"Proposal '{change.Id}' refers to an item that is gone.");
            }
        }

        return violations;
    }

    private static void CheckNode(MapState state, Node node, List<string> violations)
    {
        if (node.ParentId is null || state.FindActiveNode(node.ParentId) is not { } parent)
        {
            violations.Add($"Node '{node.Id}' has no parent on the map.");
            return;
        }

        if (node.Status == SuggestionStatus.Accepted && parent.Status != SuggestionStatus.Accepted)
        {
            violations.Add($"Accepted node '{node.Id}' is under a proposal.");
        }

        var visited = new HashSet<string>(StringComparer.Ordinal) { node.Id };
        for (var current = parent; current is not null; current = NextParent(state, current))
        {
            if (!visited.Add(current.Id))
            {
                violations.Add($"Node '{node.Id}' is part of a cycle.");
                return;
            }
        }
    }

    private static Node? NextParent(MapState state, Node node) =>
        node.ParentId is null ? null : state.Nodes.GetValueOrDefault(node.ParentId);

    private static void CheckEdge(MapState state, Edge edge, List<string> violations)
    {
        var from = state.FindActiveNode(edge.FromId);
        var to = state.FindActiveNode(edge.ToId);
        if (from is null || to is null || from.Id == to.Id)
        {
            violations.Add($"Cross-link '{edge.Id}' does not connect two different nodes on the map.");
        }
        else if (edge.Status == SuggestionStatus.Accepted
            && (from.Status != SuggestionStatus.Accepted || to.Status != SuggestionStatus.Accepted))
        {
            violations.Add($"Accepted cross-link '{edge.Id}' is connected to a proposal.");
        }
    }
}
