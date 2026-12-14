namespace MindMapTogether.Domain.Maps;

/// <summary>The lists of the outcome. The summary is a single text.</summary>
public enum OutcomeSection { KeyIdeas, Decisions, OpenQuestions, NextSteps }

/// <summary>The live result of the map (README section 9).</summary>
/// <param name="SummaryEditedBy">Who wrote the summary; null when it belongs to the Builder.</param>
/// <param name="Removed">What people took out, so that the Builder does not bring it back. Null is the same as empty.</param>
public sealed record Outcome(
    string MapId,
    string Summary,
    IReadOnlyList<OutcomeItem> KeyIdeas,
    IReadOnlyList<OutcomeItem> Decisions,
    IReadOnlyList<OutcomeItem> OpenQuestions,
    IReadOnlyList<NextStep> NextSteps,
    DateTimeOffset UpdatedAt,
    Actor? SummaryEditedBy = null,
    IReadOnlyList<RemovedOutcomeItem>? Removed = null)
{
    public static Outcome Empty(string mapId, DateTimeOffset timestamp) =>
        new(mapId, string.Empty, [], [], [], [], timestamp);
}

/// <summary>What the items of all sections have in common.</summary>
public interface IOutcomeItem
{
    /// <summary>Identifies the item within its section.</summary>
    string Id { get; }

    string Text { get; }

    /// <summary>The node this item came from.</summary>
    string? NodeId { get; }

    /// <summary>
    /// The person who wrote or changed the item. From then on agents cannot change it. Null when it
    /// belongs to the Builder. Set by the rules, never taken from the sender.
    /// </summary>
    Actor? EditedBy { get; }
}

/// <param name="Text">The idea, decision, question or risk.</param>
/// <param name="Detail">Extra explanation, such as a rationale or a mitigation.</param>
public sealed record OutcomeItem(
    string Id, string Text, string? Detail = null, string? NodeId = null, Actor? EditedBy = null) : IOutcomeItem;

public sealed record NextStep(
    string Id,
    string Text,
    string? Owner = null,
    DateOnly? DueDate = null,
    string? NodeId = null,
    Actor? EditedBy = null) : IOutcomeItem;

public sealed record RemovedOutcomeItem(OutcomeSection Section, string Id, string Text, string? NodeId);
