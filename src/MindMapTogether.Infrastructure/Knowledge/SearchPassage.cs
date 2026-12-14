namespace MindMapTogether.Infrastructure.Knowledge;

/// <summary>A passage as it is stored in the index.</summary>
/// <param name="Id">The document and the number of the passage, so reading again replaces it.</param>
/// <param name="Vector">Only sent to the service; it never comes back.</param>
internal sealed record SearchPassage(
    string Id,
    string TenantId,
    string MapId,
    string DocumentId,
    string PassageId,
    int Number,
    string Kind,
    string Title,
    string? Url,
    string? Location,
    string? Section,
    string Text,
    ReadOnlyMemory<float>? Vector = null);
