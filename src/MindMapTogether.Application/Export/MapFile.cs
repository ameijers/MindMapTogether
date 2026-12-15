using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Export;

/// <summary>
/// A map as a file of its own, to keep it or to start a new map from it. Only what was accepted is in
/// it. Chat, documents, runs, costs and the people on the map are not.
/// </summary>
/// <param name="Format">Always <see cref="FormatName"/>, so that another JSON file is recognised.</param>
/// <param name="Version">Goes up when an older version of the app can no longer read the file.</param>
/// <param name="Layout">Missing in files from before layouts existed, which were all balanced.</param>
public sealed record MapFile(
    string Format,
    int Version,
    DateTimeOffset ExportedAt,
    string Title,
    string Goal,
    OutcomeType OutcomeType,
    Phase Phase,
    string RootNodeId,
    IReadOnlyList<MapFileNode> Nodes,
    IReadOnlyList<MapFileLink> Links,
    MapFileOutcome Outcome,
    MapLayout Layout = MapLayout.Balanced)
{
    public const string FormatName = "mindmaptogether";
    public const int CurrentVersion = 1;

    public static MapFile From(MapReport report) =>
        new(
            FormatName,
            CurrentVersion,
            report.CreatedAt,
            report.Map.Title,
            report.Map.Goal,
            report.Map.OutcomeType,
            report.State.Phase,
            report.Root.Node.Id,
            [.. report.Nodes.Select(MapFileNode.From)],
            [.. report.Links.Select(link => new MapFileLink(link.From.Id, link.To.Id, link.Relation))],
            MapFileOutcome.From(report.Outcome),
            report.Map.Settings.Layout);
}

/// <param name="ParentId">Null for the root. The nodes are in the order of the outline.</param>
/// <param name="Position">Only when somebody placed the node by hand.</param>
/// <param name="Task">Only on an Action node that has one.</param>
/// <param name="Style">Only when somebody chose a look.</param>
public sealed record MapFileNode(
    string Id,
    string? ParentId,
    string Label,
    string? Body,
    NodeType Type,
    Priority? Priority,
    IReadOnlyList<string> Tags,
    IReadOnlyList<MapFileSource> Sources,
    Position? Position,
    NodeTask? Task = null,
    NodeStyle? Style = null)
{
    public static MapFileNode From(Node node) =>
        new(
            node.Id, node.ParentId, node.Label, node.Body, node.Type, node.Priority, node.Tags,
            [.. node.Sources.Select(source => new MapFileSource(
                source.Kind, source.Title, source.Location, source.Snippet, source.Url,
                FoundOnInternet: source.DocumentId.Length == 0))],
            node.ManualPosition,
            node.Type == NodeType.Action ? node.Task : null,
            node.Style);
}

/// <summary>Where a node got its information. The document itself is not in the file.</summary>
/// <param name="FoundOnInternet">Found by an agent, so it never was a document on the map.</param>
public sealed record MapFileSource(
    SourceKind Kind, string Title, string? Location, string? Snippet, string? Url, bool FoundOnInternet = false)
{
    /// <summary>Stands for a document of the map that the file came from, which is not on the new map.</summary>
    public const string ImportedDocumentId = "imported";
}

public sealed record MapFileLink(string FromId, string ToId, RelationType Relation);

public sealed record MapFileOutcome(
    string Summary,
    IReadOnlyList<MapFileOutcomeItem> KeyIdeas,
    IReadOnlyList<MapFileOutcomeItem> Decisions,
    IReadOnlyList<MapFileOutcomeItem> OpenQuestions,
    IReadOnlyList<MapFileNextStep> NextSteps)
{
    public static MapFileOutcome From(Outcome outcome) =>
        new(
            outcome.Summary,
            [.. outcome.KeyIdeas.Select(MapFileOutcomeItem.From)],
            [.. outcome.Decisions.Select(MapFileOutcomeItem.From)],
            [.. outcome.OpenQuestions.Select(MapFileOutcomeItem.From)],
            [.. outcome.NextSteps.Select(step => new MapFileNextStep(step.Text, step.Owner, step.DueDate, step.NodeId))]);
}

public sealed record MapFileOutcomeItem(string Text, string? Detail, string? NodeId)
{
    public static MapFileOutcomeItem From(OutcomeItem item) => new(item.Text, item.Detail, item.NodeId);
}

public sealed record MapFileNextStep(string Text, string? Owner, DateOnly? DueDate, string? NodeId);
