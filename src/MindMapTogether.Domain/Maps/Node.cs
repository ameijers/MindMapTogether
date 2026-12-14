namespace MindMapTogether.Domain.Maps;

/// <summary>One item on the map. Only the root node has no parent.</summary>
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
    bool IsDeleted = false);

/// <summary>Canvas position set by hand. Nodes without one are placed by auto-layout.</summary>
public sealed record Position(double X, double Y);

public enum SourceKind { Document, Web }

/// <param name="DocumentId">The document on the map. It can have been deleted since.</param>
/// <param name="Location">For people: the page or the heading.</param>
/// <param name="PassageId">The passage in the document.</param>
public sealed record SourceRef(
    SourceKind Kind,
    string DocumentId,
    string Title,
    string? Location,
    string? Snippet,
    string? Url,
    string? PassageId = null);
