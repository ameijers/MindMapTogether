using System.Text.Json;
using MindMapTogether.Application;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Infrastructure.Cosmos;
using static MindMapTogether.Infrastructure.Tests.TestMap;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class SnapshotPartsTests
{
    private static readonly MapState State = MapState.Create(
        "tenant", "map", Root, "Topic", Alice, DateTimeOffset.UnixEpoch);

    private static readonly IReadOnlyList<SnapshotPartDocument> Parts =
        SnapshotParts.Create(State, SnapshotParts.UsedBy(State));

    private static readonly SnapshotHeaderDocument Header = SnapshotParts.CreateHeader(
        State, Parts.ToDictionary(part => part.Number, part => part.Version));

    [Fact]
    public void Documents_of_the_same_moment_give_the_state() =>
        SnapshotParts.Combine(Header, Parts).ShouldNotBeNull().Nodes.Keys.ShouldBe([Root]);

    [Fact]
    public void Documents_of_different_moments_are_refused()
    {
        SnapshotParts.Combine(Header, [Parts[0] with { Version = 1 }]).ShouldBeNull();
        SnapshotParts.Combine(Header, []).ShouldBeNull();
        SnapshotParts.Combine(Header, [.. Parts, Parts[0] with { Number = Parts[0].Number + 1 }]).ShouldBeNull();
    }

    [Fact]
    public void Outcome_that_was_stored_before_people_could_edit_it_still_loads()
    {
        const string stored = """
            {
              "mapId": "map", "summary": "Text", "keyIdeas": [{ "id": "1", "text": "Idea", "detail": null, "nodeId": "a" }],
              "decisions": [], "openQuestions": [], "nextSteps": [{ "id": "1", "text": "Call", "owner": null, "dueDate": null, "nodeId": null }],
              "updatedAt": "2026-01-01T00:00:00+00:00"
            }
            """;

        var outcome = JsonSerializer.Deserialize<Outcome>(stored, MapJson.CreateOptions()).ShouldNotBeNull();

        outcome.SummaryEditedBy.ShouldBeNull();
        outcome.KeyIdeas.ShouldHaveSingleItem().EditedBy.ShouldBeNull();
        outcome.NextSteps.ShouldHaveSingleItem().EditedBy.ShouldBeNull();
        outcome.Removed.ShouldBeNull();
    }

    [Theory]
    [InlineData("root", 8)]
    [InlineData("a", 10)]
    [InlineData("019413a0-0000-7000-8000-000000000000", 14)]
    public void Place_of_an_item_never_changes(string itemId, int number) =>
        SnapshotParts.NumberOf(itemId).ShouldBe(number, "Existing maps are stored with these numbers.");
}
