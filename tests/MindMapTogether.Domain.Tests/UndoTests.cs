using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class UndoTests
{
    private readonly Scenario _map = new();

    public static TheoryData<OperationPayload> UndoableOperations =>
    [
        new AddNodePayload("n", "a", "N"),
        new UpdateNodePayload("a", "New", "Body", NodeType.Risk, [], ["t"]),
        new MoveNodePayload("a", "c"),
        new SetNodePositionPayload("a", new Position(1, 2)),
        new DeleteNodePayload("a"),
        new AddEdgePayload("n", "b", "c", RelationType.Supports),
        new DeleteEdgePayload("e"),
        new MergeNodesPayload(["b", "a"], "AB"),
        new SetPriorityPayload("a", Priority.High),
        new AddNodesPayload("c", [new NewNode("p", null, "P"), new NewNode("q", "p", "Q")]),
        new SetTaskPayload("t", new NodeTask(true, "Bob", new DateOnly(2027, 1, 15))),
        new SetStylePayload("a", new NodeStyle(NodeColor.Blue, NodeIcon.Rocket, NodeShape.Square)),
        new SetGroupPayload("a", "g", "Group", NodeColor.Teal, ["b"]),
        new DeleteGroupPayload("c", "g0"),
        new AddParentPayload("b", "c"),
        new RemoveParentPayload("t", "a"),
        new AcceptSuggestionPayload("ghost"),
        new RejectSuggestionPayload("ghost"),
        new AcceptRunPayload(Scenario.Run),
        new RejectRunPayload(Scenario.Run),
        new SetPhasePayload(Phase.Shape),
        new UpdateOutcomePayload("Summary"),
        new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "idea", "Other idea", "Detail"),
        new SetOutcomeItemPayload(OutcomeSection.NextSteps, "new", "Call", Owner: "Bob"),
        new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, "idea"),
    ];

    [Theory]
    [MemberData(nameof(UndoableOperations), DisableDiscoveryEnumeration = true)]
    public void Undo_restores_the_map_and_undoing_that_redoes_it(OperationPayload payload)
    {
        PrepareMap();
        var before = Snapshot.VisibleContentOf(_map.State);

        var done = _map.Do(payload);
        var after = Snapshot.VisibleContentOf(_map.State);
        after.ShouldNotBe(before);

        var undone = _map.Do(Scenario.UndoOf(done));
        Snapshot.VisibleContentOf(_map.State).ShouldBe(before);

        _map.Do(Scenario.UndoOf(undone));
        Snapshot.VisibleContentOf(_map.State).ShouldBe(after);
    }

    [Fact]
    public void Every_other_operation_type_has_an_undo_test()
    {
        UndoableOperations.Select(row => row.Data.Type).Distinct().Append(OperationType.Undo)
            .ShouldBe(Enum.GetValues<OperationType>(), ignoreOrder: true);
    }

    [Fact]
    public void Undo_keeps_later_changes_to_other_fields()
    {
        _map.WithNodes("a");
        var rename = _map.Do(new UpdateNodePayload("a", Label: "New"));
        _map.DoAs(Scenario.Bob, new UpdateNodePayload("a", Body: "Bob's text"));

        _map.Do(Scenario.UndoOf(rename));

        _map.Node("a").Label.ShouldBe("a");
        _map.Node("a").Body.ShouldBe("Bob's text");
    }

    [Fact]
    public void Undo_does_not_overwrite_a_later_change_to_the_same_field()
    {
        _map.WithNodes("a");
        var rename = _map.Do(new UpdateNodePayload("a", Label: "New"));
        _map.DoAs(Scenario.Bob, new UpdateNodePayload("a", Label: "Bob's name"));

        _map.Refused(Scenario.UndoOf(rename)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_works_only_once()
    {
        _map.WithNodes("a");
        var rename = _map.Do(new UpdateNodePayload("a", Label: "New"));
        _map.Do(Scenario.UndoOf(rename));

        _map.Refused(Scenario.UndoOf(rename)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_of_an_added_node_is_refused_when_others_built_on_it()
    {
        var withChild = _map.Do(new AddNodePayload("a", Scenario.Root, "A"));
        _map.DoAs(Scenario.Bob, new AddNodePayload("child", "a", "Child"));
        var edited = _map.Do(new AddNodePayload("b", Scenario.Root, "B"));
        _map.DoAs(Scenario.Bob, new UpdateNodePayload("b", "Bob's name"));
        var linked = _map.Do(new AddNodePayload("c", Scenario.Root, "C"));
        _map.DoAs(Scenario.Bob, new AddEdgePayload("e", "c", "b", RelationType.Supports));

        _map.Refused(Scenario.UndoOf(withChild)).ShouldBe(RejectionReason.UndoConflict);
        _map.Refused(Scenario.UndoOf(edited)).ShouldBe(RejectionReason.UndoConflict);
        _map.Refused(Scenario.UndoOf(linked)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_of_a_deletion_is_refused_when_the_parent_is_gone()
    {
        _map.WithNodes("a", "a>b");
        var deletion = _map.Do(new DeleteNodePayload("b"));
        _map.DoAs(Scenario.Bob, new DeleteNodePayload("a"));

        _map.Refused(Scenario.UndoOf(deletion)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_of_a_move_is_refused_when_it_would_create_a_cycle()
    {
        _map.WithNodes("a", "a>b");
        var move = _map.Do(new MoveNodePayload("b", Scenario.Root));
        _map.DoAs(Scenario.Bob, new MoveNodePayload("a", "b"));

        _map.Refused(Scenario.UndoOf(move)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_is_not_blocked_by_a_renumbering_of_siblings()
    {
        _map.WithNodes("a", "z");
        var added = _map.Do(new AddNodePayload("mine", Scenario.Root, "Mine", BeforeNodeId: "z"));
        for (var i = 0; i < 30; i++)
        {
            _map.DoAs(Scenario.Bob, new AddNodePayload($"n{i}", Scenario.Root, "N", BeforeNodeId: "z"));
        }

        _map.Node("mine").Order.ShouldNotBe(added.Changes.Nodes.Single().After.Order);
        _map.Do(Scenario.UndoOf(added));
        _map.Node("mine").IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void Undo_of_phase_and_outcome_respects_later_changes()
    {
        var phase = _map.Do(new SetPhasePayload(Phase.Diverge));
        var outcome = _map.Do(new UpdateOutcomePayload(Summary: "Mine"));
        _map.DoAs(Scenario.Bob, new SetPhasePayload(Phase.Shape));
        _map.DoAs(Scenario.Bob, new UpdateOutcomePayload(Summary: "Bob's"));

        _map.Refused(Scenario.UndoOf(phase)).ShouldBe(RejectionReason.UndoConflict);
        _map.Refused(Scenario.UndoOf(outcome)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_of_an_outcome_item_works_while_the_Builder_changes_the_same_list()
    {
        _map.DoAs(Scenario.Explorer, new UpdateOutcomePayload(
            KeyIdeas: [new OutcomeItem("1", "One"), new OutcomeItem("2", "Two")]));
        var removal = _map.Do(new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, "1"));
        _map.DoAs(Scenario.Explorer, new UpdateOutcomePayload(
            KeyIdeas: [new OutcomeItem("2", "Two, but better"), new OutcomeItem("3", "Three")]));

        _map.Do(Scenario.UndoOf(removal));

        _map.State.Outcome.KeyIdeas.Select(item => item.Text).ShouldBe(["One", "Two, but better", "Three"]);
        _map.State.Outcome.Removed.ShouldBeNull();
    }

    [Fact]
    public void Undo_of_an_outcome_item_does_not_overwrite_what_somebody_else_made_of_it()
    {
        var mine = _map.Do(new SetOutcomeItemPayload(OutcomeSection.Decisions, "1", "Mine"));
        _map.DoAs(Scenario.Bob, new SetOutcomeItemPayload(OutcomeSection.Decisions, "1", "Bob's"));

        _map.Refused(Scenario.UndoOf(mine)).ShouldBe(RejectionReason.UndoConflict);
    }

    [Fact]
    public void Undo_without_the_original_changes_is_refused()
    {
        _map.WithNodes("a");

        _map.Refused(new UndoPayload("op-1")).ShouldBe(RejectionReason.InvalidPayload);
    }

    private void PrepareMap()
    {
        _map.WithNodes("a", "a>b", "c");
        _map.Do(new AddNodePayload("t", "c", "Task", NodeType.Action));
        _map.Do(new UpdateNodePayload("a", Body: "Text"));
        _map.Do(new AddEdgePayload("e", "a", "c", RelationType.DependsOn));
        _map.Do(new SetGroupPayload("c", "g0", "Tasks", NodeColor.Green, ["t"]));
        _map.Do(new AddParentPayload("t", "a"));
        _map.Propose(new AddNodePayload("ghost", "a", "Ghost"));
        _map.Propose(new AddEdgePayload("ghost-link", "c", "b", RelationType.Supports));
        _map.Propose(new SetPriorityPayload("b", Priority.Low));
        _map.DoAs(Scenario.Explorer, new UpdateOutcomePayload(
            KeyIdeas: [new OutcomeItem("first", "First"), new OutcomeItem("idea", "Idea"), new OutcomeItem("last", "Last")]));
    }
}
