using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tools;

/// <summary>Suggesting changes to the map.</summary>
internal sealed partial class AgentToolbox
{
    private const string Suggested = "Suggested.";

    private const string AlreadySuggested =
        "Such a change has already been suggested here, and people have not decided yet.";

    private const string NeedsSource =
        "Evidence needs a source: the id of a passage that you found with search_documents in this turn. Nothing was suggested.";

    [Description("Suggests new nodes. People accept or reject them. Put all your suggestions in one call.")]
    public Task<string> ProposeNodesAsync(
        [Description("The nodes, in the order in which they should appear.")] IReadOnlyList<NodeInput> nodes,
        CancellationToken cancellationToken) =>
        ForEachAsync(nodes, (state, node) => ProposeNodeAsync(state, node, cancellationToken), cancellationToken);

    private async Task<string> ProposeNodeAsync(MapState state, NodeInput input, CancellationToken cancellationToken)
    {
        if (!TryFindSources(input.Sources, out var sources, out var unknown))
        {
            return unknown;
        }

        if (input.Type == NodeType.Evidence && sources is null)
        {
            return NeedsSource;
        }

        if (FindNode(state, input.ParentId) is not { } parent)
        {
            return MissingNode(input.ParentId);
        }

        var label = UntrustedText.OneLine(input.Label);
        if (state.Nodes.Values.FirstOrDefault(node => node.IsActive() && HasLabel(node, label)) is { } existing)
        {
            return $"This is already on the map as {round.Aliases.Of(existing.Id)}. Nothing was suggested.";
        }

        var nodeId = NewId();
        if (await ProposeAsync(
            state, new AddNodePayload(nodeId, parent.Id, label, input.Type, Trimmed(input.Body), sources),
            cancellationToken) is { } problem)
        {
            return problem;
        }

        result.ProposedNodeIds.Add(nodeId);
        return $"Suggested as {round.Aliases.Of(nodeId)}.";
    }

    [Description("Suggests other texts or another type for existing nodes. People accept or reject it.")]
    public Task<string> ProposeUpdateAsync(
        [Description("One item per node, with only what should change.")] IReadOnlyList<UpdateInput> updates,
        CancellationToken cancellationToken) =>
        ForEachAsync(updates, (state, update) => SuggestUpdateAsync(state, update, cancellationToken), cancellationToken);

    private async Task<string> SuggestUpdateAsync(
        MapState state, UpdateInput input, CancellationToken cancellationToken)
    {
        if (!TryFindAccepted(state, input.NodeId, out var node, out var problem)
            || !TryFindSources(input.Sources, out var sources, out problem))
        {
            return problem;
        }

        if (input.Type == NodeType.Evidence && sources is null && node.Sources.Count == 0)
        {
            return NeedsSource;
        }

        var label = Trimmed(input.Label) is { } text ? UntrustedText.OneLine(text) : null;
        var body = Trimmed(input.Body);
        var payload = new UpdateNodePayload(
            node.Id,
            label == node.Label ? null : label,
            body == node.Body ? null : body,
            input.Type == node.Type ? null : input.Type,
            sources is null || sources.All(node.Sources.Contains) ? null : [.. node.Sources.Union(sources)]);
        if (payload is { Label: null, Body: null, NodeType: null, Sources: null })
        {
            return $"{input.NodeId} is already like that.";
        }

        return HasOpen<UpdateNodePayload>(state, other => other.NodeId == node.Id)
            ? AlreadySuggested
            : await ProposeAsync(state, payload, cancellationToken) ?? Suggested;
    }

    [Description("Suggests to move nodes, each with everything below it, to another parent. People accept or reject it.")]
    public Task<string> ProposeMoveAsync(
        [Description("One item per node.")] IReadOnlyList<MoveInput> moves, CancellationToken cancellationToken) =>
        ForEachAsync(moves, (state, move) => SuggestMoveAsync(state, move, cancellationToken), cancellationToken);

    private async Task<string> SuggestMoveAsync(MapState state, MoveInput input, CancellationToken cancellationToken)
    {
        if (!TryFindAccepted(state, input.NodeId, out var node, out var problem))
        {
            return problem;
        }

        if (FindNode(state, input.NewParentId) is not { } parent)
        {
            return MissingNode(input.NewParentId);
        }

        if (node.ParentId == parent.Id)
        {
            return $"{input.NodeId} is already there.";
        }

        return HasOpen<MoveNodePayload>(state, other => other.NodeId == node.Id)
            ? AlreadySuggested
            : await ProposeAsync(state, new MoveNodePayload(node.Id, parent.Id), cancellationToken) ?? Suggested;
    }

    [Description("Suggests to merge nodes that mean the same. The first one stays, with the new label, and gets everything that is below the others. People accept or reject it.")]
    public Task<string> ProposeMergeAsync(
        [Description("One item per group of nodes that mean the same.")] IReadOnlyList<MergeInput> merges,
        CancellationToken cancellationToken) =>
        ForEachAsync(merges, (state, merge) => SuggestMergeAsync(state, merge, cancellationToken), cancellationToken);

    private async Task<string> SuggestMergeAsync(MapState state, MergeInput input, CancellationToken cancellationToken)
    {
        var ids = new List<string>();
        foreach (var alias in input.NodeIds)
        {
            if (!TryFindAccepted(state, alias, out var node, out var problem))
            {
                return problem;
            }

            ids.Add(node.Id);
        }

        return HasOpen<MergeNodesPayload>(state, other => other.NodeIds.Intersect(ids).Any())
            ? AlreadySuggested
            : await ProposeAsync(
                state, new MergeNodesPayload(ids, UntrustedText.OneLine(input.Label)), cancellationToken) ?? Suggested;
    }

    [Description("Suggests how important nodes are. People accept or reject it.")]
    public Task<string> SetPriorityAsync(
        [Description("One item per node.")] IReadOnlyList<PriorityInput> priorities,
        CancellationToken cancellationToken) =>
        ForEachAsync(priorities, (state, item) => SuggestPriorityAsync(state, item, cancellationToken), cancellationToken);

    private async Task<string> SuggestPriorityAsync(
        MapState state, PriorityInput input, CancellationToken cancellationToken)
    {
        if (!TryFindAccepted(state, input.NodeId, out var node, out var problem))
        {
            return problem;
        }

        if (node.Priority == input.Priority)
        {
            return $"{input.NodeId} already has that priority.";
        }

        return HasOpen<SetPriorityPayload>(state, other => other.NodeId == node.Id)
            ? AlreadySuggested
            : await ProposeAsync(state, new SetPriorityPayload(node.Id, input.Priority), cancellationToken) ?? Suggested;
    }

    [Description("Suggests a cross-link between two nodes that are not parent and child. People accept or reject it.")]
    public Task<string> ProposeLinkAsync(
        [Description("Node where the link starts, such as n12.")] string fromId,
        [Description("Node where the link ends.")] string toId,
        [Description("Read it as: from, relation, to.")] RelationType relation,
        CancellationToken cancellationToken) =>
        SuggestAsync(
            async state =>
            {
                if (FindNode(state, fromId) is not { } from)
                {
                    return MissingNode(fromId);
                }

                return FindNode(state, toId) is { } to
                    ? await ProposeAsync(
                        state, new AddEdgePayload(NewId(), from.Id, to.Id, relation), cancellationToken) ?? Suggested
                    : MissingNode(toId);
            },
            cancellationToken);

    /// <summary>A change can only be suggested for something that people have agreed to have on the map.</summary>
    private bool TryFindAccepted(
        MapState state, string alias, [NotNullWhen(true)] out Node? node, [NotNullWhen(false)] out string? problem)
    {
        node = FindNode(state, alias);
        problem = node switch
        {
            null => MissingNode(alias),
            { Status: SuggestionStatus.Proposed } =>
                $"{alias} is only a suggestion itself. Wait until people have accepted it.",
            _ => null,
        };
        return problem is null;
    }

    /// <summary>Only passages that were really found can be a source. Null when none were given.</summary>
    private bool TryFindSources(
        IReadOnlyList<string>? ids, out IReadOnlyList<SourceRef>? sources, [NotNullWhen(false)] out string? problem)
    {
        var found = new List<SourceRef>();
        problem = null;
        sources = null;
        foreach (var id in ids ?? [])
        {
            if (!result.Passages.TryGetValue(id.Trim(), out var source))
            {
                problem = $"There is no passage {id}. {NeedsSource}";
                return false;
            }

            found.Add(source);
        }

        sources = found.Count > 0 ? [.. found.Distinct()] : null;
        return true;
    }

    private static bool HasOpen<T>(MapState state, Func<T, bool> isAboutTheSame)
        where T : OperationPayload =>
        state.ProposedChanges.Values.Any(change =>
            change.Status == SuggestionStatus.Proposed && change.Payload is T payload && isAboutTheSame(payload));

    private static bool HasLabel(Node node, string label) =>
        string.Equals(UntrustedText.OneLine(node.Label), label, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A new node as the model writes it.</summary>
internal sealed record NodeInput(
    [property: Description("Node to put it under, such as n12.")] string ParentId,
    [property: Description("Two to six words.")] string Label,
    [property: Description("The kind of node.")] NodeType Type,
    [property: Description("One or two sentences of explanation, when the label needs it.")] string? Body = null,
    [property: Description("Ids of passages from the documents that it is based on, such as s1. Required for evidence, and otherwise left out.")]
    IReadOnlyList<string>? Sources = null);

internal sealed record UpdateInput(
    [property: Description("The node, such as n12.")] string NodeId,
    [property: Description("The new label; leave it out to keep the old one.")] string? Label = null,
    [property: Description("The new explanation; leave it out to keep the old one.")] string? Body = null,
    [property: Description("The new type; leave it out to keep the old one.")] NodeType? Type = null,
    [property: Description("Ids of passages that support the node, such as s1. They are added to its sources.")]
    IReadOnlyList<string>? Sources = null);

internal sealed record MoveInput(
    [property: Description("The node to move, such as n12.")] string NodeId,
    [property: Description("Node to put it under. This can be one that you have just suggested.")] string NewParentId);

internal sealed record MergeInput(
    [property: Description("Two or more nodes, such as n12. The first one stays.")] IReadOnlyList<string> NodeIds,
    [property: Description("Two to six words that cover all of them.")] string Label);

internal sealed record PriorityInput(
    [property: Description("The node, such as n12.")] string NodeId,
    [property: Description("How important it is for the goal.")] Priority Priority);
