using System.ComponentModel;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tools;

/// <summary>Looking at the map and in the documents.</summary>
internal sealed partial class AgentToolbox
{
    private const int MaxSearchResults = 10;
    private const int MaxBranchDepth = 6;
    private const int MaxPassages = 5;
    private const int MaxPassageLength = 1_500;
    private const int MaxSnippetLength = 500;

    [Description("Gets an outline of the whole map as it is now.")]
    public async Task<string> GetMapSummaryAsync(CancellationToken cancellationToken) =>
        await FindStateAsync(cancellationToken) is { } state
            ? round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, services.Options.MaxMapTokens))
            : MapIsGone;

    [Description("Gets one branch of the map with the explanation of every node.")]
    public async Task<string> GetSubtreeAsync(
        [Description("Node at the top of the branch, such as n12.")] string nodeId,
        [Description("How many levels below it, 1 to 6.")] int depth,
        CancellationToken cancellationToken)
    {
        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        return FindNode(state, nodeId) is { } node
            ? round.Untrusted.Wrap(MapOutline.OfBranch(
                state, node, round.Aliases, services.Options.MaxMapTokens, Math.Clamp(depth, 1, MaxBranchDepth)))
            : NoSuchNode(nodeId);
    }

    [Description("Finds nodes by words in their label or explanation. Use it to prevent duplicates.")]
    public async Task<string> SearchNodesAsync(
        [Description("One or more words.")] string query, CancellationToken cancellationToken)
    {
        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var found = state.Nodes.Values
            .Where(node => node.IsActive())
            .Select(node => (Node: node, Hits: words.Count(word => Contains(node.Label, word) || Contains(node.Body, word))))
            .Where(item => item.Hits > 0)
            .OrderByDescending(item => item.Hits).ThenBy(item => item.Node.Id, StringComparer.Ordinal)
            .Take(MaxSearchResults)
            .Select(item => MapOutline.Line(item.Node, round.Aliases, withBody: true))
            .ToList();
        return found.Count > 0 ? round.Untrusted.Wrap(string.Join('\n', found)) : "Nothing found.";
    }

    [Description("Searches the documents of this map. Every passage has an id such as s1, which you give as the source of what you base on it.")]
    public async Task<string> SearchDocumentsAsync(
        [Description("What you want to know, as a question or as words that the document would use.")] string query,
        CancellationToken cancellationToken)
    {
        if (!await services.Knowledge.HasDocumentsAsync(round.TenantId, round.MapId, cancellationToken))
        {
            return "This map has no documents, so there is nothing to base evidence on.";
        }

        var passages = await services.Knowledge.SearchAsync(
            round.TenantId, round.MapId, query, MaxPassages, cancellationToken);
        if (passages.Count == 0)
        {
            return "The documents say nothing about this.";
        }

        var lines = new List<string>();
        foreach (var (text, source) in passages)
        {
            var id = $"s{result.Passages.Count + 1}";
            result.Passages.Add(id, source with { Snippet = source.Snippet ?? Cut(text, MaxSnippetLength) });
            var place = source.Location is null ? null : $", {UntrustedText.OneLine(source.Location)}";
            lines.Add($"{id} ({UntrustedText.OneLine(source.Title)}{place}): {Cut(text, MaxPassageLength)}");
        }

        return round.Untrusted.Wrap(string.Join('\n', lines));
    }

    private static bool Contains(string? text, string word) =>
        text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    private static string Cut(string text, int maxLength)
    {
        var line = UntrustedText.OneLine(text);
        return line.Length <= maxLength ? line : $"{line[..(maxLength - 1)]}…";
    }
}
