using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Export;

/// <summary>A node in an export, with what is below it in the order of the map.</summary>
public sealed record ReportNode(Node Node, IReadOnlyList<ReportNode> Children);

/// <summary>A link between two nodes besides the tree.</summary>
public sealed record ReportLink(Node From, Node To, RelationType Relation);

/// <summary>
/// What an export contains: only what was accepted. Open and rejected suggestions are left out, and
/// only counted, so that a reader knows that the map was not finished.
/// </summary>
public sealed class MapReport
{
    private MapReport(Map map, MapState state, DateTimeOffset createdAt)
    {
        Map = map;
        State = state;
        CreatedAt = createdAt;

        var accepted = state.Nodes.Values
            .Where(node => node.IsActive() && node.Status == SuggestionStatus.Accepted)
            .ToDictionary(node => node.Id, StringComparer.Ordinal);
        var children = accepted.Values
            .Where(node => node.ParentId is not null)
            .OrderBy(node => node.Order)
            .ThenBy(node => node.Id, StringComparer.Ordinal)
            .ToLookup(node => node.ParentId!, StringComparer.Ordinal);

        Root = Build(accepted[state.RootNodeId], children);
        Nodes = [.. Flatten(Root)];
        Links =
        [
            .. state.Edges.Values
                .Where(edge => edge.IsActive() && edge.Status == SuggestionStatus.Accepted)
                .Where(edge => accepted.ContainsKey(edge.FromId) && accepted.ContainsKey(edge.ToId))
                .OrderBy(edge => edge.Id, StringComparer.Ordinal)
                .Select(edge => new ReportLink(accepted[edge.FromId], accepted[edge.ToId], edge.Relation)),
        ];
        OpenSuggestions =
            state.Nodes.Values.Count(node => node.IsActive() && node.Status == SuggestionStatus.Proposed)
            + state.Edges.Values.Count(edge => edge.IsActive() && edge.Status == SuggestionStatus.Proposed)
            + state.ProposedChanges.Values.Count(change => change.Status == SuggestionStatus.Proposed);
    }

    public Map Map { get; }

    public MapState State { get; }

    public DateTimeOffset CreatedAt { get; }

    public Outcome Outcome => State.Outcome;

    public ReportNode Root { get; }

    /// <summary>All accepted nodes in the order of the outline, the root first.</summary>
    public IReadOnlyList<Node> Nodes { get; }

    public IReadOnlyList<ReportLink> Links { get; }

    /// <summary>Suggestions that nobody accepted or rejected yet.</summary>
    public int OpenSuggestions { get; }

    /// <summary>Risks on the map that the Outcome does not mention yet.</summary>
    public IReadOnlyList<Node> OtherRisks
    {
        get
        {
            var mentioned = Outcome.OpenQuestions.Select(item => item.NodeId)
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            return [.. Nodes.Where(node => node.Type == NodeType.Risk && !mentioned.Contains(node.Id))];
        }
    }

    /// <summary>Every source once, in the order in which the outline first uses it.</summary>
    public IReadOnlyList<SourceRef> Sources =>
        [.. Nodes.SelectMany(node => node.Sources).DistinctBy(source => (source.Title, source.Url, source.Location))];

    public static MapReport Create(Map map, MapState state, DateTimeOffset createdAt) => new(map, state, createdAt);

    /// <summary>A name for the file: the title without characters that file systems refuse, and the date.</summary>
    public string FileName(string extension)
    {
        var title = new string([.. Map.Title.Select(character =>
            char.IsLetterOrDigit(character) || character is ' ' or '-' or '_' ? character : ' ')]);
        title = string.Join(' ', title.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (title.Length > 60)
        {
            title = title[..60].TrimEnd();
        }

        return $"{(title.Length == 0 ? "Map" : title)} {CreatedAt:yyyy-MM-dd}.{extension}";
    }

    private static ReportNode Build(Node node, ILookup<string, Node> children) =>
        new(node, [.. children[node.Id].Select(child => Build(child, children))]);

    private static IEnumerable<Node> Flatten(ReportNode root)
    {
        var pending = new Stack<ReportNode>();
        pending.Push(root);
        while (pending.TryPop(out var current))
        {
            yield return current.Node;
            for (var i = current.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(current.Children[i]);
            }
        }
    }
}
