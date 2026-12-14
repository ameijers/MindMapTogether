using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

/// <summary>Stores what is known about the documents of a map; their content is in <see cref="IDocumentStore"/>.</summary>
public interface IDocumentRepository
{
    /// <summary>In the order in which they were added.</summary>
    Task<IReadOnlyList<DocumentInfo>> ListAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    Task<DocumentInfo?> GetAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken);

    Task AddAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken);

    /// <summary>Returns false when the document was deleted in the meantime.</summary>
    Task<bool> UpdateAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken);

    /// <summary>Returns false when the document does not exist.</summary>
    Task<bool> DeleteAsync(string tenantId, string mapId, string documentId, CancellationToken cancellationToken);
}
