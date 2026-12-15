using System.Diagnostics;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tests;

/// <summary>
/// Agents read the map as an outline in every turn. On a map of 500 nodes with groups and extra
/// parents that has to stay quick, and within its token budget.
/// </summary>
public sealed class LargeMapOutlineTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_outline_of_a_map_of_500_nodes_is_quick_and_fits_its_budget()
    {
        var state = LargeMap();
        state.Nodes.Count.ShouldBe(501);

        var outline = MapOutline.OfMap(state, new NodeAliases(), maxTokens: 6_000, withBodies: true);
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            outline = MapOutline.OfMap(state, new NodeAliases(), maxTokens: 6_000, withBodies: true);
        }

        (watch.Elapsed / 10).ShouldBeLessThan(TimeSpan.FromMilliseconds(100));
        UntrustedText.Tokens(outline).ShouldBeLessThanOrEqualTo(6_000);
        outline.ShouldContain("(group \"Together\")");
        outline.ShouldContain("(also under ");
    }

    private static MapState LargeMap()
    {
        var actor = new Actor(ActorKind.Human, "alice", "Alice");
        var state = MapState.Create("tenant", "map", "root", "Topic", actor, Start);

        void Do(OperationPayload payload)
        {
            var seq = state.Version + 1;
            var operation = new Operation(
                $"op-{seq}", "tenant", "map", seq, actor, payload, SuggestionStatus.Accepted, null, null,
                Start.AddMinutes(seq));
            state = state.Apply(operation).ShouldBeOfType<OperationResult.Applied>(payload.ToString()).State;
        }

        var topics = new List<string>();
        for (var m = 0; m < 8; m++)
        {
            Do(new AddNodePayload($"m{m}", "root", $"Main branch {m}"));
            for (var t = 0; t < 6; t++)
            {
                Do(new AddNodePayload($"m{m}t{t}", $"m{m}", $"Topic {m}.{t}"));
                topics.Add($"m{m}t{t}");
            }
        }

        for (var i = 0; state.Nodes.Count <= 500; i++)
        {
            Do(new AddNodePayload($"n{i}", topics[i % topics.Count], $"Idea {i}", Body: "Why it matters."));
            if (i % 25 == 0)
            {
                Do(new AddParentPayload($"n{i}", topics[(i + 1) % topics.Count]));
            }
        }

        foreach (var topic in topics.Where((_, index) => index % 2 == 0))
        {
            Do(new SetGroupPayload(
                topic, $"g{topic}", "Together", NodeColor.Teal, [.. state.ChildrenOf(topic).Take(3).Select(node => node.Id)]));
        }

        return state;
    }
}
