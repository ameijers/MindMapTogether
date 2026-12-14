using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Contracts;

public sealed record ChatMessageResponse(
    string Id,
    string MapId,
    Actor Author,
    MessageKind Kind,
    string Content,
    IReadOnlyList<string> Mentions,
    IReadOnlyList<string> LinkedNodeIds,
    string? RunId,
    string? ClientMessageId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<HumanQuestion>? Questions,
    string? DocumentId,
    decimal? Cost,
    Checkpoint? Checkpoint)
{
    public static ChatMessageResponse From(ChatMessage message) => new(
        message.Id, message.MapId, message.Author, message.Kind, message.Content, message.Mentions,
        message.LinkedNodeIds, message.RunId, message.ClientMessageId, message.CreatedAt,
        message.Questions, message.DocumentId, message.Cost, message.Checkpoint);
}
