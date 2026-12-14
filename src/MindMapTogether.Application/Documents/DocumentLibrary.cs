using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

public sealed record LibraryDocument(DocumentInfo Document, IReadOnlyList<DocumentPassage> Passages);

/// <summary>What the agents can read. Does not check who asks: that happened before they started.</summary>
public sealed class DocumentLibrary(
    IDocumentRepository documents, IDocumentStore store, IDocumentReader reader, IKnowledgeService knowledge)
{
    /// <summary>False when one of the services that documents need is not set up.</summary>
    public bool IsAvailable => knowledge.IsAvailable && store.IsAvailable && reader.IsAvailable;

    /// <summary>The documents of which there is text.</summary>
    public async Task<IReadOnlyList<DocumentInfo>> ListAsync(
        string tenantId, string mapId, CancellationToken cancellationToken) =>
        IsAvailable
            ? [.. (await documents.ListAsync(tenantId, mapId, cancellationToken)).Where(document => document.HasText())]
            : [];

    /// <summary>The passages that fit the question best, without those of documents that were just deleted.</summary>
    public async Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken)
    {
        var present = (await ListAsync(tenantId, mapId, cancellationToken))
            .Select(document => document.Id).ToHashSet(StringComparer.Ordinal);
        if (present.Count == 0)
        {
            return [];
        }

        var found = await knowledge.SearchAsync(tenantId, mapId, query, maxCount, cancellationToken);
        return [.. found.Where(passage => present.Contains(passage.Source.DocumentId))];
    }

    /// <summary>The whole text of one document; null when there is none.</summary>
    public async Task<LibraryDocument?> ReadAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        IsAvailable
        && await documents.GetAsync(tenantId, mapId, documentId, cancellationToken) is { } document
        && document.HasText()
        && await store.GetTextAsync(tenantId, mapId, documentId, cancellationToken) is { } passages
            ? new LibraryDocument(document, passages)
            : null;
}
