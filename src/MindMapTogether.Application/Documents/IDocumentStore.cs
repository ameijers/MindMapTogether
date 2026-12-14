using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

/// <summary>Keeps the files that people added, and the text that was read from files and links.</summary>
public interface IDocumentStore
{
    bool IsAvailable { get; }

    Task SaveOriginalAsync(
        string tenantId, string mapId, string documentId, byte[] content, CancellationToken cancellationToken);

    /// <summary>The file as it was uploaded; null when there is none.</summary>
    Task<byte[]?> GetOriginalAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken);

    Task SaveTextAsync(
        string tenantId, string mapId, string documentId, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken);

    /// <summary>Null when the document has not been read.</summary>
    Task<IReadOnlyList<DocumentPassage>?> GetTextAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken);

    Task DeleteAsync(string tenantId, string mapId, string documentId, CancellationToken cancellationToken);

    Task DeleteMapAsync(string tenantId, string mapId, CancellationToken cancellationToken);
}
