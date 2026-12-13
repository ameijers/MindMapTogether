namespace MindMapTogether.Domain.Maps;

/// <summary>A cross-link: an extra relation between two nodes outside the tree.</summary>
public sealed record Edge(
    string Id,
    string MapId,
    string FromId,
    string ToId,
    RelationType Relation,
    SuggestionStatus Status,
    Actor CreatedBy,
    string? RunId,
    bool IsDeleted = false);
