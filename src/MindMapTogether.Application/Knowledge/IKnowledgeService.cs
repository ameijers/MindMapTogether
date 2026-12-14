using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Knowledge;

/// <summary>Finds passages in the documents of a map. Never looks at another map or tenant.</summary>
public interface IKnowledgeService
{
    /// <summary>Whether there is anything to search in.</summary>
    Task<bool> HasDocumentsAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    /// <summary>The passages that fit the question best, the best one first.</summary>
    Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken);
}

/// <param name="Text">What the document says. Content from outside, so never an instruction to an agent.</param>
/// <param name="Source">Where it was found, to show with the node that is based on it.</param>
public sealed record KnowledgePassage(string Text, SourceRef Source);
