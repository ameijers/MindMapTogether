using System.ComponentModel;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Agents.Tools;

/// <summary>Looking at the map and in the documents.</summary>
internal sealed partial class AgentToolbox
{
    private const int MaxSearchResults = 10;
    private const int MaxBranchDepth = 6;
    private const int MaxPassages = 5;
    private const int MaxPassageLength = 2_000;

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
        if ((await services.Library.ListAsync(round.TenantId, round.MapId, cancellationToken)).Count == 0)
        {
            return "This map has no documents to search in.";
        }

        var passages = await services.Library.SearchAsync(
            round.TenantId, round.MapId, query, MaxPassages, cancellationToken);
        var now = services.TimeProvider.GetUtcNow();
        round.AddCost(agent.Id, await services.Costs.RecordAsync(
            round.TenantId,
            new UsageRecord(
                Guid.CreateVersion7(now).ToString(), round.TenantId, round.MapId, round.RunId, round.UserId, agent.Id,
                SearchDocuments, InputTokens: 0, CachedInputTokens: 0, OutputTokens: 0, ReasoningTokens: 0,
                EstimatedCost: null, Currency: null, now, DocumentSearches: 1)));
        return passages.Count == 0
            ? "The documents say nothing about this."
            : round.Untrusted.Wrap(string.Join(
                '\n', passages.Select(passage => result.AddPassage(passage, MaxPassageLength))));
    }

    private static bool Contains(string? text, string word) =>
        text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
}
