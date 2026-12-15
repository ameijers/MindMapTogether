using System.Text.Json.Serialization;

namespace MindMapTogether.Domain.Maps;

/// <summary>One item on the map. Only the root node has no parent.</summary>
/// <param name="Style">How it looks, chosen by people. Everyone sees the same.</param>
/// <param name="ExtraParentIds">
/// Other nodes it also belongs under, besides its home parent (<paramref name="ParentId"/>), which
/// decides where it is drawn. Null when there are none.
/// </param>
/// <param name="Groups">Frames around some of its children. Null when there are none.</param>
/// <param name="Task">Only for actions: whether it is done, who does it and when. Kept when the type changes.</param>
public sealed record Node(
    string Id,
    string MapId,
    string? ParentId,
    string Label,
    string? Body,
    NodeType Type,
    SuggestionStatus Status,
    Actor CreatedBy,
    IReadOnlyList<SourceRef> Sources,
    Priority? Priority,
    Position? ManualPosition,
    int Order,
    IReadOnlyList<string> Tags,
    string? RunId,
    bool IsDeleted = false,
    NodeTask? Task = null,
    NodeStyle? Style = null,
    IReadOnlyList<string>? ExtraParentIds = null,
    IReadOnlyList<NodeGroup>? Groups = null);

/// <summary>An action as a task. Set by people only.</summary>
/// <param name="Owner">Free text: a name, a team or an email address.</param>
public sealed record NodeTask(bool Done, string? Owner, DateOnly? DueDate)
{
    [JsonIgnore]
    public bool IsEmpty => !Done && Owner is null && DueDate is null;
}

/// <summary>A named, coloured frame around some children of one node.</summary>
/// <param name="NodeIds">In the order they were chosen; the layout keeps them together.</param>
public sealed record NodeGroup(string Id, string Label, NodeColor Color, IReadOnlyList<string> NodeIds)
{
    // The members by content: after loading from storage they are a different list.
    public bool Equals(NodeGroup? other) =>
        other is not null && Id == other.Id && Label == other.Label && Color == other.Color
        && NodeIds.SequenceEqual(other.NodeIds);

    public override int GetHashCode() => HashCode.Combine(Id, Label, Color, NodeIds.Count);
}

/// <summary>The look of a node, chosen by people. Null fields keep the standard look.</summary>
public sealed record NodeStyle(NodeColor? Color, NodeIcon? Icon, NodeShape? Shape)
{
    [JsonIgnore]
    public bool IsEmpty => Color is null && Icon is null && Shape is null;
}

/// <summary>Named colours, so that every client picks a shade that works in light and dark mode.</summary>
public enum NodeColor { Red, Orange, Yellow, Green, Teal, Blue, Purple, Pink, Grey }

public enum NodeIcon
{
    Star, Flag, Heart, Lightbulb, Warning, Question, Check, Clock, Calendar, Money, People, Person,
    Location, Target, Rocket, Lock, Chat, Document, Leaf, Trophy, ThumbUp, ThumbDown, Fire, Pin,
}

/// <summary>Rounded is the standard card; Underline is only the text on a line.</summary>
public enum NodeShape { Rounded, Pill, Square, Underline }

/// <summary>Canvas position set by hand. Nodes without one are placed by auto-layout.</summary>
public sealed record Position(double X, double Y);

public enum SourceKind { Document, Web }

/// <param name="DocumentId">
/// The document on the map. It can have been deleted since. Empty for something that an agent found on
/// the internet: that is not kept, so there is only the address and a summary of what it says.
/// </param>
/// <param name="Location">For people: the page, the heading or the web site.</param>
/// <param name="PassageId">The passage in the document.</param>
public sealed record SourceRef(
    SourceKind Kind,
    string DocumentId,
    string Title,
    string? Location,
    string? Snippet,
    string? Url,
    string? PassageId = null);
