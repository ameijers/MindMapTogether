using System.Diagnostics;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

/// <summary>
/// A map of 500 nodes with groups and extra parents. Every operation ends by tidying up the whole
/// map, so that must stay quick. The limits are far above what a laptop needs; they only catch work
/// that grows with the square of the number of nodes.
/// </summary>
public sealed class LargeMapTests
{
    private const int Size = 500;

    [Fact]
    public void Operations_on_a_map_of_500_nodes_stay_quick()
    {
        var map = LargeMap();
        map.State.Nodes.Count.ShouldBe(Size + 1);

        var operations = new OperationPayload[]
        {
            new AddNodePayload("x", "m1t1", "X"),
            new MoveNodePayload("m1t1", "m2"),
            new SetGroupPayload("m3t3", "gx", "New group", NodeColor.Blue, [.. map.ChildrenOf("m3t3").Take(3)]),
            new AddParentPayload("n7", "m5t5"),
            new DeleteNodePayload("m4"),
        };
        var times = operations.Select(payload => TimeOf(map, payload)).Order().ToList();

        times[^1].ShouldBeLessThan(TimeSpan.FromMilliseconds(100), "the slowest operation");
    }

    private static TimeSpan TimeOf(Scenario map, OperationPayload payload)
    {
        var operation = map.NewOperation(Scenario.Alice, payload, SuggestionStatus.Accepted, runId: null);
        map.State.Apply(operation);
        var watch = Stopwatch.StartNew();
        map.State.Apply(operation).ShouldBeOfType<OperationResult.Applied>(payload.ToString());
        return watch.Elapsed;
    }

    /// <summary>8 main branches of 6 topics with ideas below them; a group on every other topic.</summary>
    internal static Scenario LargeMap()
    {
        var map = new Scenario();
        var topics = new List<string>();
        for (var m = 0; m < 8; m++)
        {
            map.Do(new AddNodePayload($"m{m}", Scenario.Root, $"Main branch {m}"));
            for (var t = 0; t < 6; t++)
            {
                map.Do(new AddNodePayload($"m{m}t{t}", $"m{m}", $"Topic {m}.{t}"));
                topics.Add($"m{m}t{t}");
            }
        }

        for (var i = 0; map.State.Nodes.Count <= Size; i++)
        {
            map.Do(new AddNodePayload($"n{i}", topics[i % topics.Count], $"Idea {i}"));
            if (i % 25 == 0)
            {
                map.Do(new AddParentPayload($"n{i}", topics[(i + 1) % topics.Count]));
            }
        }

        foreach (var topic in topics.Where((_, index) => index % 2 == 0))
        {
            map.Do(new SetGroupPayload(topic, $"g{topic}", "Together", NodeColor.Teal, [.. map.ChildrenOf(topic).Take(3)]));
        }

        return map;
    }
}
