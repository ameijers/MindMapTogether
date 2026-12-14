using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Infrastructure.Knowledge;

/// <summary>Used when no search service is set up. Finds nothing.</summary>
internal sealed class NoKnowledgeService : IKnowledgeService
{
    public bool IsAvailable => false;

    public Task<long> IndexAsync(
        string tenantId, DocumentInfo document, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"{SearchKnowledgeService.EndpointSetting} is not configured.");

    /// <summary>Succeeds: without a search service there is nothing to remove.</summary>
    public Task RemoveDocumentAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task RemoveMapAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<KnowledgePassage>>([]);
}
