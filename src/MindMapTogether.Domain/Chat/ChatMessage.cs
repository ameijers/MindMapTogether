using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Chat;

public enum MessageKind { Message, HandRaise, Summary, Checkpoint, System }

public sealed record ChatMessage(
    string Id,
    string TenantId,
    string MapId,
    Actor Author,
    MessageKind Kind,
    string Content,
    IReadOnlyList<string> Mentions,
    IReadOnlyList<string> LinkedNodeIds,
    string? RunId,
    string? ClientMessageId,
    DateTimeOffset CreatedAt);
