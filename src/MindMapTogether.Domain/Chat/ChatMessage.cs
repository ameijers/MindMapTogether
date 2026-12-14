using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Domain.Chat;

public enum MessageKind { Message, HandRaise, Summary, Checkpoint, System }

/// <param name="Questions">What an agent wants to know, with answers to choose from. Null for most messages.</param>
/// <param name="DocumentId">The document that a notice of the application is about.</param>
/// <param name="Cost">What the agent used for this message, with the tools and searches that it needed.</param>
/// <param name="Checkpoint">The result of a run, for the message at the end of it.</param>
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
    string? DocumentId = null,
    decimal? Cost = null,
    Checkpoint? Checkpoint = null);

/// <summary>What a run has brought, so that people can decide about it in one go.</summary>
public sealed record Checkpoint(
    RunStatus Status, RunEndReason Reason, int Rounds, RunCounts Counts, decimal Cost, string Currency);

/// <summary>A question to the people on the map.</summary>
/// <param name="Options">Answers to choose from. Anybody can also answer in their own words.</param>
public sealed record HumanQuestion(string Text, IReadOnlyList<string> Options);
