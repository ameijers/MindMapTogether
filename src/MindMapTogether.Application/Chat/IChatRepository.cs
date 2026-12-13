using MindMapTogether.Domain.Chat;

namespace MindMapTogether.Application.Chat;

public interface IChatRepository
{
    /// <summary>
    /// Saves a message. When this author already sent a message with the same client message id,
    /// nothing is saved and the earlier message is returned.
    /// </summary>
    Task<ChatMessage> AddAsync(string tenantId, ChatMessage message, CancellationToken cancellationToken);

    /// <summary>The last messages, oldest first. <paramref name="before"/> is a message id, to go further back.</summary>
    Task<IReadOnlyList<ChatMessage>> GetLatestAsync(
        string tenantId, string mapId, string? before, int maxCount, CancellationToken cancellationToken);
}
