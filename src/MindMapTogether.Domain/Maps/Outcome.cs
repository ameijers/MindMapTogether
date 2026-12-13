namespace MindMapTogether.Domain.Maps;

/// <summary>The live result of the map (README section 9).</summary>
public sealed record Outcome(
    string MapId,
    string Summary,
    IReadOnlyList<OutcomeItem> KeyIdeas,
    IReadOnlyList<OutcomeItem> Decisions,
    IReadOnlyList<OutcomeItem> OpenQuestions,
    IReadOnlyList<NextStep> NextSteps,
    DateTimeOffset UpdatedAt)
{
    public static Outcome Empty(string mapId, DateTimeOffset timestamp) =>
        new(mapId, string.Empty, [], [], [], [], timestamp);
}

/// <param name="Id">Identifies the item within its section.</param>
/// <param name="Text">The idea, decision, question or risk.</param>
/// <param name="Detail">Extra explanation, such as a rationale or a mitigation.</param>
/// <param name="NodeId">The node this item came from.</param>
public sealed record OutcomeItem(string Id, string Text, string? Detail = null, string? NodeId = null);

public sealed record NextStep(
    string Id,
    string Text,
    string? Owner = null,
    DateOnly? DueDate = null,
    string? NodeId = null);
