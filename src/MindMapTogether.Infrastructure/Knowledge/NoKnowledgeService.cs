using MindMapTogether.Application.Knowledge;

namespace MindMapTogether.Infrastructure.Knowledge;

/// <summary>Stands in until maps can have documents (build step 7). Finds nothing.</summary>
internal sealed class NoKnowledgeService : IKnowledgeService
{
    public Task<bool> HasDocumentsAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<KnowledgePassage>>([]);
}
