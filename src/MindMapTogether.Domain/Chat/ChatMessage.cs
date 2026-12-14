using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Chat;

public enum MessageKind { Message, HandRaise, Summary, Checkpoint, System }

/// <param name="Questions">What an agent wants to know, with answers to choose from. Null for most messages.</param>
/// <param name="DocumentId">The document that a notice of the application is about.</param>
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
    DateTimeOffset CreatedAt,
    IReadOnlyList<HumanQuestion>? Questions = null,
    string? DocumentId = null);

/// <summary>A question to the people on the map.</summary>
/// <param name="Options">Answers to choose from. Anybody can also answer in their own words.</param>
public sealed record HumanQuestion(string Text, IReadOnlyList<string> Options);
