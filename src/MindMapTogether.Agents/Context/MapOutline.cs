using System.Text;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Context;

/// <summary>Writes a map, or one branch of it, as text for a model.</summary>
internal static class MapOutline
{
    private const int MaxBodyLength = 300;

    /// <summary>The complete tree and its cross-links. What doesn't fit is left out, deepest levels first.</summary>
    /// <param name="acceptedOnly">Without what people have not decided about yet.</param>
    /// <param name="withBodies">With the explanation of every node.</param>
    public static string OfMap(
        MapState state, NodeAliases aliases, int maxTokens, bool acceptedOnly = false, bool withBodies = false)
    {
        if (acceptedOnly)
        {
            state = state with
            {
                Nodes = state.Nodes.RemoveRange(state.Nodes.Values
                    .Where(node => node.Status != SuggestionStatus.Accepted).Select(node => node.Id)),
                Edges = state.Edges.RemoveRange(state.Edges.Values
                    .Where(edge => edge.Status != SuggestionStatus.Accepted).Select(edge => edge.Id)),
            };
        }

        var (tree, tokensLeft) = Write(
            state, state.Nodes[state.RootNodeId], aliases, maxTokens, int.MaxValue, withBodies);

        var text = new StringBuilder(tree);
        foreach (var edge in state.Edges.Values.Where(edge => edge.IsActive()).OrderBy(edge => edge.Id, StringComparer.Ordinal))
        {
            var line = $"\nLink: {aliases.Of(edge.FromId)} {edge.Relation} {aliases.Of(edge.ToId)}{Suggested(edge.Status, edge.CreatedBy)}";
            tokensLeft -= UntrustedText.Tokens(line);
            if (tokensLeft < 0)
            {
                break;
            }

            text.Append(line);
        }

        return text.ToString();
    }

    /// <summary>One branch, with the explanation of every node.</summary>
    public static string OfBranch(MapState state, Node node, NodeAliases aliases, int maxTokens, int depth) =>
        Write(state, node, aliases, maxTokens, depth, withBodies: true).Text;

    /// <summary>One node on one line.</summary>
    /// <param name="state">When given, also the group the node is in and the other nodes it is under.</param>
    public static string Line(Node node, NodeAliases aliases, bool withBody, MapState? state = null)
    {
        var body = withBody && node.Body is { Length: > 0 } text ? $": {Shorten(UntrustedText.OneLine(text))}" : null;
        return $"{aliases.Of(node.Id)} [{node.Type}] {UntrustedText.OneLine(node.Label)}"
            + (node.Priority is { } priority ? $" (priority {priority})" : null)
            + Task(node)
            + (node.Tags.Count > 0 ? $" (tags: {string.Join(", ", node.Tags.Select(UntrustedText.OneLine))})" : null)
            + (state is null ? null : Structure(state, node, aliases))
            + $"{Suggested(node.Status, node.CreatedBy)}{body}";
    }

    /// <summary>Set by people only, like the task.</summary>
    private static string? Structure(MapState state, Node node, NodeAliases aliases)
    {
        var parents = node.ExtraParentsOf()
            .Where(id => state.Nodes.TryGetValue(id, out var parent) && parent.IsActive())
            .Select(aliases.Of)
            .ToList();
        return (state.GroupOf(node) is { } group ? $" (group \"{UntrustedText.OneLine(group.Label)}\")" : null)
            + (parents.Count > 0 ? $" (also under {string.Join(", ", parents)})" : null);
    }

    /// <summary>Set by people only, so the agents read it as what was agreed.</summary>
    private static string? Task(Node node) =>
        node.Type == NodeType.Action && node.Task is { } task
            ? $" (task: {(task.Done ? "done" : "open")}"
                + (task.Owner is { } owner ? $", owner {UntrustedText.OneLine(owner)}" : null)
                + (task.DueDate is { } due ? $", due {due:yyyy-MM-dd}" : null) + ")"
            : null;

    private static (string Text, int TokensLeft) Write(
        MapState state, Node start, NodeAliases aliases, int maxTokens, int maxDepth, bool withBodies)
    {
        var childrenOf = state.Nodes.Values
            .Where(node => node.IsActive() && node.ParentId is not null)
            .OrderBy(node => node.Order).ThenBy(node => node.Id, StringComparer.Ordinal)
            .ToLookup(node => node.ParentId!, StringComparer.Ordinal);

        // Level by level, so that a budget that is too small costs details and not whole branches.
        var lines = new Dictionary<string, string>(StringComparer.Ordinal);
        var queue = new Queue<(Node Node, int Depth)>([(start, 0)]);
        var tokensLeft = maxTokens;
        while (queue.TryDequeue(out var item))
        {
            var line = $"{new string(' ', item.Depth * 2)}- {Line(item.Node, aliases, withBodies, state)}";
            tokensLeft -= UntrustedText.Tokens(line);
            if (tokensLeft < 0 && lines.Count > 0)
            {
                break;
            }

            lines.Add(item.Node.Id, line);
            if (item.Depth < maxDepth)
            {
                foreach (var child in childrenOf[item.Node.Id])
                {
                    queue.Enqueue((child, item.Depth + 1));
                }
            }
        }

        var text = new StringBuilder();
        var stack = new Stack<Node>([start]);
        while (stack.TryPop(out var node))
        {
            var children = childrenOf[node.Id].ToList();
            var shown = children.Where(child => lines.ContainsKey(child.Id)).ToList();
            text.Append(text.Length > 0 ? "\n" : null).Append(lines[node.Id]);
            if (shown.Count < children.Count)
            {
                text.Append(" (").Append(children.Count - shown.Count).Append(" more below)");
            }

            foreach (var child in shown.AsEnumerable().Reverse())
            {
                stack.Push(child);
            }
        }

        return (text.ToString(), Math.Max(tokensLeft, 0));
    }

    private static string? Suggested(SuggestionStatus status, Actor by) =>
        status == SuggestionStatus.Proposed ? $" (suggested by {UntrustedText.OneLine(by.DisplayName)}, not accepted yet)" : null;

    private static string Shorten(string text) =>
        text.Length <= MaxBodyLength ? text : $"{text[..MaxBodyLength]}…";
}
