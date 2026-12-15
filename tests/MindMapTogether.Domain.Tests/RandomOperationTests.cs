using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Domain.Tests;

/// <summary>
/// Long random sessions with fixed seeds. Whatever people and agents do, in whatever order, the map
/// must stay valid, and the log must lead to exactly the same map again.
/// </summary>
public sealed class RandomOperationTests
{
    private const int Sessions = 40;
    private const int StepsPerSession = 250;

    private static readonly AgentRun AutoAcceptRun = new(
        Scenario.Run, "tenant", "map", RunMode.Autopilot, 3, 0, 1m, 0m, AcceptancePolicy.AutoAcceptLowRisk,
        null, RunStatus.Running, "alice", DateTimeOffset.UnixEpoch, null);

    [Fact]
    public void Random_sessions_keep_the_map_valid_and_replayable()
    {
        var applied = Enum.GetValues<OperationType>().ToDictionary(type => type, _ => 0);

        for (var seed = 0; seed < Sessions; seed++)
        {
            var log = RunSession(new Random(seed), $"seed {seed}", out var final);
            log.ForEach(entry => applied[entry.Operation.Type]++);

            var replayed = log.Aggregate(
                new Scenario().State,
                (state, entry) => state.Apply(entry.Operation).ShouldBeOfType<OperationResult.Applied>().State);
            Snapshot.Of(replayed).ShouldBe(Snapshot.Of(final), $"seed {seed}");
        }

        // Guards the test itself: a type that never succeeds here would not really be tested.
        applied.Where(entry => entry.Value < 20).ShouldBeEmpty();
    }

    private static List<AppliedOperation> RunSession(Random random, string because, out MapState state)
    {
        var map = new Scenario();
        state = map.State;
        var log = new List<AppliedOperation>();

        for (var step = 1; step <= StepsPerSession; step++)
        {
            var actor = Pick(random, [Scenario.Alice, Scenario.Bob, Scenario.Explorer, Scenario.Explorer]);
            var payload = RandomPayload(random, state, actor, log, step);
            var run = actor.Kind == ActorKind.Agent
                ? AutoAcceptRun with { Policy = Pick(random, Enum.GetValues<AcceptancePolicy>()) }
                : null;

            var seq = state.Version + 1;
            var operation = new Operation(
                $"op-{seq}", state.TenantId, state.MapId, seq, actor, payload,
                SuggestionPolicy.Decide(state, actor, payload, run), run?.Id, null, DateTimeOffset.UnixEpoch);

            if (state.Apply(operation) is OperationResult.Applied result)
            {
                MapInvariants.FindViolations(result.State).ShouldBeEmpty($"{because}, step {step}: {payload}");
                state = result.State;
                log.Add(new AppliedOperation(operation, result.Changes));
            }
        }

        return log;
    }

    private static OperationPayload RandomPayload(
        Random random, MapState state, Actor actor, List<AppliedOperation> log, int step)
    {
        // Includes removed items on purpose, as if the sender was looking at an old version.
        string Node() => Pick(random, [.. state.Nodes.Keys.Order(StringComparer.Ordinal)]);
        string Action() => Pick(random, [.. state.Nodes.Values.Where(node => node.Type == NodeType.Action)
            .Select(node => node.Id).Order(StringComparer.Ordinal).Append(Node())]);
        string Edge() => Pick(random, [.. state.Edges.Keys.Order(StringComparer.Ordinal), "none"]);
        string Suggestion() => Pick(
            random,
            [
                .. state.Nodes.Values.Where(node => node.Status == SuggestionStatus.Proposed).Select(node => node.Id)
                    .Concat(state.Edges.Values.Where(edge => edge.Status == SuggestionStatus.Proposed)
                        .Select(edge => edge.Id))
                    .Concat(state.ProposedChanges.Values.Where(change => change.Status == SuggestionStatus.Proposed)
                        .Select(change => change.Id))
                    .Order(StringComparer.Ordinal),
                "none",
            ]);

        return random.Next(37) switch
        {
            <= 7 => new AddNodePayload(
                $"n{step}", Node(), $"Node {step}", Pick(random, Enum.GetValues<NodeType>()),
                BeforeNodeId: random.Next(2) == 0 ? Node() : null),
            8 => new UpdateNodePayload(Node(), $"Label {step}"),
            9 => new UpdateNodePayload(Node(), Body: $"Body {step}", Tags: [$"t{step % 3}"]),
            10 or 11 => new MoveNodePayload(Node(), Node(), random.Next(2) == 0 ? Node() : null),
            12 => new SetNodePositionPayload(Node(), new Position(step, step)),
            13 => new DeleteNodePayload(Node()),
            14 or 15 => new AddEdgePayload($"e{step}", Node(), Node(), Pick(random, Enum.GetValues<RelationType>())),
            16 => new DeleteEdgePayload(Edge()),
            17 => new MergeNodesPayload([Node(), Node(), Node()], $"Merged {step}"),
            18 => new SetPriorityPayload(Node(), Pick(random, Enum.GetValues<Priority>())),
            19 or 20 => new AcceptSuggestionPayload(Suggestion()),
            21 => new RejectSuggestionPayload(Suggestion()),
            22 => random.Next(4) == 0 ? new AcceptRunPayload(Scenario.Run) : new SetPhasePayload(RandomPhase(random)),
            23 => random.Next(4) == 0 ? new RejectRunPayload(Scenario.Run) : new SetPhasePayload(RandomPhase(random)),
            24 => actor.Kind == ActorKind.Human
                ? new UpdateOutcomePayload(Summary: $"Summary {step}")
                : new UpdateOutcomePayload(
                    KeyIdeas: [new OutcomeItem($"o{random.Next(9)}", $"Idea {step}"), new OutcomeItem($"o{step % 9}", "Idea")]),
            25 => new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, $"o{random.Next(9)}", $"My idea {step}"),
            26 or 27 => new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, $"o{random.Next(9)}"),
            28 => new AddNodesPayload(
                Node(), [new NewNode($"l{step}", null, $"List {step}"), new NewNode($"l{step}a", $"l{step}", "Item")],
                BeforeNodeId: random.Next(2) == 0 ? Node() : null),
            29 => new SetTaskPayload(
                Action(), random.Next(4) == 0 ? null : new NodeTask(random.Next(2) == 0, $"Owner {step % 3}", null)),
            30 => new SetStylePayload(
                Node(), random.Next(4) == 0 ? null : new NodeStyle(Pick(random, Enum.GetValues<NodeColor>()), null, null)),
            31 => RandomGroup(random, state, step, Node()),
            32 => RandomGroupDelete(random, state, Node()),
            33 or 34 => new AddParentPayload(Node(), Node()),
            35 => RandomParentRemoval(random, state, Node()),
            _ => RandomUndo(random, actor, log),
        };
    }

    private static SetGroupPayload RandomGroup(Random random, MapState state, int step, string nodeId)
    {
        // Aimed at a real parent with its own children, or two random nodes rarely qualify.
        var parentId = state.Nodes.TryGetValue(nodeId, out var node) ? node.ParentId ?? nodeId : nodeId;
        var siblings = state.Nodes.Values.Where(other => other.ParentId == parentId)
            .Select(other => other.Id).Order(StringComparer.Ordinal).Append(nodeId).ToList();
        return new SetGroupPayload(
            parentId, $"g{random.Next(4)}", $"Group {step}", NodeColor.Teal, [nodeId, Pick(random, siblings)]);
    }

    private static DeleteGroupPayload RandomGroupDelete(Random random, MapState state, string nodeId)
    {
        var groups = state.Nodes.Values.SelectMany(node => (node.Groups ?? []).Select(group => (node.Id, group.Id)))
            .Order().ToList();
        var (parentId, groupId) = groups.Count == 0 || random.Next(4) == 0 ? (nodeId, $"g{random.Next(4)}") : Pick(random, groups);
        return new DeleteGroupPayload(parentId, groupId);
    }

    private static RemoveParentPayload RandomParentRemoval(Random random, MapState state, string nodeId)
    {
        var links = state.Nodes.Values.SelectMany(node => (node.ExtraParentIds ?? []).Select(parentId => (node.Id, parentId)))
            .Order().ToList();
        var (childId, parentId) = links.Count == 0 || random.Next(4) == 0 ? (nodeId, nodeId) : Pick(random, links);
        return new RemoveParentPayload(childId, parentId);
    }

    private static UndoPayload RandomUndo(Random random, Actor actor, List<AppliedOperation> log)
    {
        var recent = log.Where(entry => entry.Operation.Actor == actor).TakeLast(5).ToList();
        return recent.Count == 0 ? new UndoPayload("none") : Scenario.UndoOf(Pick(random, recent));
    }

    private static Phase RandomPhase(Random random) => Pick(random, Enum.GetValues<Phase>());

    private static T Pick<T>(Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];
}
