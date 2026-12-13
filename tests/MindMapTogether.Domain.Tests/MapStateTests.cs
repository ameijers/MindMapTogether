using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class MapStateTests
{
    private readonly Scenario _map = new Scenario().WithNodes("a", "a>b", "c");

    [Fact]
    public void Create_gives_a_map_with_only_the_central_topic()
    {
        var state = new Scenario().State;

        state.Version.ShouldBe(0);
        state.Phase.ShouldBe(Phase.Seed);
        state.Nodes.Values.Single().Label.ShouldBe("Topic");
        MapInvariants.FindViolations(state).ShouldBeEmpty();
    }

    [Fact]
    public void Apply_does_not_change_the_original_state()
    {
        var original = _map.State;
        var before = Snapshot.Of(original);

        _map.Do(new DeleteNodePayload("a"));

        Snapshot.Of(original).ShouldBe(before);
    }

    [Fact]
    public void Apply_throws_for_operations_that_do_not_belong_here()
    {
        var operation = _map.NewOperation(
            Scenario.Alice, new DeleteNodePayload("a"), SuggestionStatus.Accepted, runId: null);

        Should.Throw<ArgumentException>(() => _map.State.Apply(operation with { TenantId = "other" }));
        Should.Throw<ArgumentException>(() => _map.State.Apply(operation with { MapId = "other" }));
        Should.Throw<ArgumentException>(() => _map.State.Apply(operation with { Seq = operation.Seq + 1 }));
        Should.Throw<ArgumentException>(() => _map.State.Apply(operation with { Seq = operation.Seq - 1 }));
    }

    [Fact]
    public void Invariants_detect_every_kind_of_damage()
    {
        _map.Do(new AddEdgePayload("e", "a", "c", RelationType.Supports));
        var change = _map.Propose(new UpdateNodePayload("c", "New"));
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        var valid = _map.State;
        MapState WithNode(Node node) => valid with { Nodes = valid.Nodes.SetItem(node.Id, node) };
        MapState WithEdge(Edge edge) => valid with { Edges = valid.Edges.SetItem(edge.Id, edge) };
        var edge = valid.Edges["e"];

        MapState[] damaged =
        [
            WithNode(valid.Nodes[Scenario.Root] with { IsDeleted = true }),
            WithNode(valid.Nodes["a"] with { ParentId = null }),
            WithNode(valid.Nodes["a"] with { ParentId = "nowhere" }),
            WithNode(valid.Nodes["a"] with { ParentId = "b" }),
            WithNode(valid.Nodes["a"] with { ParentId = "ghost" }),
            WithNode(valid.Nodes["a"] with { IsDeleted = true }),
            WithEdge(edge with { ToId = "a" }),
            WithEdge(edge with { ToId = "nowhere" }),
            WithEdge(edge with { ToId = "ghost" }),
            WithEdge(edge with { Id = "e2" }),
            valid with
            {
                ProposedChanges = valid.ProposedChanges.SetItem(
                    change, valid.ProposedChanges[change] with { Payload = new DeleteNodePayload("nowhere") }),
            },
        ];

        MapInvariants.FindViolations(valid).ShouldBeEmpty();
        damaged.ShouldAllBe(state => MapInvariants.FindViolations(state).Count > 0);
    }
}
