using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class ListAndTaskTests
{
    private static readonly NodeTask Task = new(Done: false, "Bob", new DateOnly(2027, 1, 15));

    private readonly Scenario _map = new();

    [Fact]
    public void AddNodes_puts_a_whole_list_on_the_map_in_one_go()
    {
        _map.WithNodes("a", "b");

        _map.Do(new AddNodesPayload(
            Scenario.Root,
            [
                new NewNode("x", null, " X "), new NewNode("x1", "x", "X1"), new NewNode("x2", "x", "X2"),
                new NewNode("y", null, "Y", NodeType.Action),
            ],
            BeforeNodeId: "b"));

        _map.ChildrenOf(Scenario.Root).ShouldBe(["a", "x", "y", "b"]);
        _map.ChildrenOf("x").ShouldBe(["x1", "x2"]);
        _map.Node("x").Label.ShouldBe("X");
        _map.Node("y").Type.ShouldBe(NodeType.Action);
        _map.Node("x1").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.State.Version.ShouldBe(3);
    }

    [Fact]
    public void AddNodes_changes_nothing_when_one_node_is_wrong()
    {
        _map.WithNodes("a");
        var before = Snapshot.Of(_map.State);

        _map.Refused(new AddNodesPayload(Scenario.Root, [])).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddNodesPayload(
                Scenario.Root,
                [.. Enumerable.Range(0, PayloadLimits.MaxNewNodes + 1).Select(i => new NewNode($"n{i}", null, "N"))]))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("x", null, "X"), new NewNode("y", null, " ")]))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("x", null, "X"), new NewNode("x", null, "X")]))
            .ShouldNotBe(default);
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("a", null, "Taken id")]))
            .ShouldNotBe(default);
        _map.Refused(new AddNodesPayload("nowhere", [new NewNode("x", null, "X")]))
            .ShouldBe(RejectionReason.NodeNotFound);

        Snapshot.Of(_map.State).ShouldBe(before);
    }

    [Fact]
    public void AddNodes_keeps_every_node_inside_the_list()
    {
        _map.WithNodes("a");

        // Below a node that was already on the map, or below a node further down the list.
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("x", "a", "X")]))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("x", "y", "X"), new NewNode("y", null, "Y")]))
            .ShouldNotBe(default);
        _map.Refused(new AddNodesPayload(Scenario.Root, [new NewNode("x", "x", "X")]))
            .ShouldNotBe(default);
    }

    [Fact]
    public void AddNodes_is_for_people_only_and_not_below_a_suggestion()
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        var list = new AddNodesPayload(Scenario.Root, [new NewNode("x", null, "X")]);

        _map.RefusedAs(Scenario.Explorer, list, SuggestionStatus.Proposed).ShouldBe(RejectionReason.ActorNotAllowed);
        _map.Refused(list with { ParentId = "ghost" }).ShouldNotBe(default);
    }

    [Fact]
    public void One_undo_removes_the_whole_list_unless_somebody_built_on_it()
    {
        _map.WithNodes("a");
        var before = Snapshot.VisibleContentOf(_map.State);
        var list = new AddNodesPayload(Scenario.Root, [new NewNode("x", null, "X"), new NewNode("x1", "x", "X1")]);

        _map.Do(Scenario.UndoOf(_map.Do(list)));
        Snapshot.VisibleContentOf(_map.State).ShouldBe(before);

        var again = _map.Do(list with { Nodes = [new NewNode("y", null, "Y"), new NewNode("y1", "y", "Y1")] });
        _map.DoAs(Scenario.Bob, new AddNodePayload("bob", "y1", "Bob's"));
        _map.Refused(Scenario.UndoOf(again)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void SetTask_makes_an_action_a_task_and_clears_it_again()
    {
        _map.Do(new AddNodePayload("a", Scenario.Root, "Call the bank", NodeType.Action));

        _map.Do(new SetTaskPayload("a", Task with { Owner = "  Bob " }));
        _map.Node("a").Task.ShouldBe(Task);

        _map.Do(new SetTaskPayload("a", Task with { Done = true }));
        _map.Node("a").Task.ShouldBe(Task with { Done = true });

        _map.Do(new SetTaskPayload("a", new NodeTask(false, " ", null)));
        _map.Node("a").Task.ShouldBeNull();
    }

    [Fact]
    public void SetTask_is_only_for_actions_and_for_people()
    {
        _map.WithNodes("idea");
        _map.Do(new AddNodePayload("a", Scenario.Root, "Call", NodeType.Action));

        _map.Refused(new SetTaskPayload("idea", Task)).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetTaskPayload("nowhere", Task)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new SetTaskPayload("a", Task with { Owner = new string('x', PayloadLimits.MaxLabelLength + 1) }))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.RefusedAs(Scenario.Explorer, new SetTaskPayload("a", Task), SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.ActorNotAllowed);
    }

    [Fact]
    public void A_task_stays_when_the_type_changes_and_when_nodes_are_merged()
    {
        _map.Do(new AddNodePayload("a", Scenario.Root, "Call", NodeType.Action));
        _map.WithNodes("b");
        _map.Do(new SetTaskPayload("a", Task));

        _map.Do(new UpdateNodePayload("a", NodeType: NodeType.Idea));
        _map.Node("a").Task.ShouldBe(Task);
        _map.Do(new UpdateNodePayload("a", NodeType: NodeType.Action));

        _map.Do(new MergeNodesPayload(["a", "b"], "Call and B"));
        _map.Node("a").Task.ShouldBe(Task);
    }

    [Fact]
    public void Undo_of_a_task_works_per_field()
    {
        _map.Do(new AddNodePayload("a", Scenario.Root, "Call", NodeType.Action));
        var owner = _map.Do(new SetTaskPayload("a", Task));
        _map.DoAs(Scenario.Bob, new SetTaskPayload("a", Task with { Done = true }));

        _map.Do(Scenario.UndoOf(owner));

        // Bob ticked it off; that stays.
        _map.Node("a").Task.ShouldBe(new NodeTask(true, null, null));
    }
}
