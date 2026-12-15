using System.Text.Json.Serialization;

namespace MindMapTogether.Domain.Maps;

/// <summary>One item on the map. Only the root node has no parent.</summary>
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
    NodeTask? Task = null);

/// <summary>An action as a task. Set by people only.</summary>
/// <param name="Owner">Free text: a name, a team or an email address.</param>
public sealed record NodeTask(bool Done, string? Owner, DateOnly? DueDate)
{
    [JsonIgnore]
    public bool IsEmpty => !Done && Owner is null && DueDate is null;
}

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
