using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

/// <summary>Groups of children, and nodes below more than one node.</summary>
public sealed class StructureTests
{
    private readonly Scenario _map = new();

    private static SetGroupPayload Group(params string[] members) =>
        new(Scenario.Root, "g1", " Phase 1 ", NodeColor.Teal, members);

    [Fact]
    public void A_group_frames_children_of_one_node()
    {
        _map.WithNodes("a", "b", "c");

        _map.Do(Group("a", "b"));

        _map.Node(Scenario.Root).Groups.ShouldBe([new NodeGroup("g1", "Phase 1", NodeColor.Teal, ["a", "b"])]);
        _map.State.GroupOf(_map.Node("b"))!.Id.ShouldBe("g1");
        _map.State.GroupOf(_map.Node("c")).ShouldBeNull();
    }

    [Fact]
    public void A_node_is_in_one_group_at_a_time()
    {
        _map.WithNodes("a", "b", "c");
        _map.Do(Group("a", "b"));

        _map.Do(new SetGroupPayload(Scenario.Root, "g2", "Phase 2", NodeColor.Red, ["b", "c"]));

        _map.Node(Scenario.Root).Groups!.Select(group => (group.Id, string.Join(',', group.NodeIds)))
            .ShouldBe([("g1", "a"), ("g2", "b,c")]);
    }

    [Fact]
    public void Changing_a_group_keeps_its_place_and_deleting_it_keeps_the_nodes()
    {
        _map.WithNodes("a", "b");
        _map.Do(Group("a"));
        _map.Do(new SetGroupPayload(Scenario.Root, "g2", "Other", NodeColor.Red, ["b"]));

        _map.Do(new SetGroupPayload(Scenario.Root, "g1", "Renamed", NodeColor.Blue, ["a"]));
        _map.Node(Scenario.Root).Groups!.Select(group => group.Label).ShouldBe(["Renamed", "Other"]);

        _map.Do(new DeleteGroupPayload(Scenario.Root, "g1"));
        _map.Do(new DeleteGroupPayload(Scenario.Root, "g2"));
        _map.Node(Scenario.Root).Groups.ShouldBeNull();
        _map.ChildrenOf(Scenario.Root).ShouldBe(["a", "b"]);
    }

    [Fact]
    public void A_group_is_made_by_people_of_accepted_siblings()
    {
        _map.WithNodes("a", "b", "a>a1");
        var ghost = _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        ghost.ShouldNotBeEmpty();

        _map.Refused(Group("a", "a1")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(Group("a", "ghost")).ShouldNotBe(default);
        _map.Refused(Group()).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(Group("a", "nowhere")).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(Group("a") with { Label = " " }).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(Group("a") with { Color = (NodeColor)99 }).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new DeleteGroupPayload(Scenario.Root, "none")).ShouldBe(RejectionReason.InvalidPayload);
        _map.RefusedAs(Scenario.Explorer, Group("a"), SuggestionStatus.Proposed).ShouldBe(RejectionReason.ActorNotAllowed);

        _map.Do(new SetGroupPayload("a", "ga", "Under a", NodeColor.Grey, ["a1"]));
        _map.Refused(Group("b") with { GroupId = "ga" }).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void Members_that_move_or_go_leave_their_group_and_an_empty_group_goes_too()
    {
        _map.WithNodes("a", "b", "c", "d");
        _map.Do(Group("a", "b", "c"));

        _map.Do(new MoveNodePayload("a", "d"));
        _map.Do(new DeleteNodePayload("b"));
        _map.Node(Scenario.Root).Groups!.ShouldHaveSingleItem().NodeIds.ShouldBe(["c"]);

        _map.Do(new MoveNodePayload("c", "d"));
        _map.Node(Scenario.Root).Groups.ShouldBeNull();
    }

    [Fact]
    public void A_merge_puts_the_survivor_in_the_group_and_brings_the_groups_of_children_along()
    {
        _map.WithNodes("a", "b", "c", "b>b1", "b>b2");
        _map.Do(Group("b", "c"));
        _map.Do(new SetGroupPayload("b", "gb", "Below b", NodeColor.Pink, ["b1"]));

        _map.Do(new MergeNodesPayload(["a", "b"], "A and B"));

        _map.Node(Scenario.Root).Groups!.ShouldHaveSingleItem().NodeIds.ShouldBe(["a", "c"]);
        _map.Node("a").Groups!.ShouldHaveSingleItem().NodeIds.ShouldBe(["b1"]);
    }

    [Fact]
    public void Undo_of_a_group_brings_the_old_groups_back()
    {
        _map.WithNodes("a", "b");
        _map.Do(Group("a"));
        var change = _map.Do(Group("a", "b") with { Label = "Bigger" });

        _map.Do(Scenario.UndoOf(change));

        _map.Node(Scenario.Root).Groups.ShouldBe([new NodeGroup("g1", "Phase 1", NodeColor.Teal, ["a"])]);
    }

    [Fact]
    public void A_node_can_also_be_below_other_nodes()
    {
        _map.WithNodes("location", "opening", "permit");

        _map.Do(new AddParentPayload("permit", "location"));
        _map.Do(new AddParentPayload("permit", "opening"));

        _map.Node("permit").ParentId.ShouldBe(Scenario.Root);
        _map.Node("permit").ExtraParentIds.ShouldBe(["location", "opening"]);
        _map.State.IsAtOrBelow("permit", "opening").ShouldBeTrue();

        _map.Do(new RemoveParentPayload("permit", "location"));
        _map.Node("permit").ExtraParentIds.ShouldBe(["opening"]);
    }

    [Fact]
    public void Extra_parents_never_make_a_loop()
    {
        _map.WithNodes("a", "a>b", "c");
        _map.Do(new AddParentPayload("c", "b"));

        _map.Refused(new AddParentPayload("a", "b")).ShouldBe(RejectionReason.WouldCreateCycle);
        _map.Refused(new AddParentPayload("a", "c")).ShouldBe(RejectionReason.WouldCreateCycle);
        _map.Refused(new MoveNodePayload("a", "c")).ShouldBe(RejectionReason.WouldCreateCycle);
        _map.Refused(new AddParentPayload("b", "a")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddParentPayload("c", "b")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new AddParentPayload(Scenario.Root, "a")).ShouldNotBe(default);
        _map.Refused(new RemoveParentPayload("c", "a")).ShouldBe(RejectionReason.InvalidPayload);
        _map.RefusedAs(Scenario.Explorer, new AddParentPayload("c", "a"), SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.ActorNotAllowed);

        // The check that the relation suggestion uses agrees with the rule.
        _map.State.CanAddParent("a", "b").ShouldBeFalse();
        _map.State.CanAddParent("a", "c").ShouldBeFalse();
        _map.State.CanAddParent("b", "a").ShouldBeFalse();
        _map.State.CanAddParent(Scenario.Root, "a").ShouldBeFalse();
        _map.State.CanAddParent("c", "a").ShouldBeTrue();
    }

    [Fact]
    public void A_node_has_at_most_five_extra_parents()
    {
        _map.WithNodes("x", "p1", "p2", "p3", "p4", "p5", "p6");
        foreach (var parent in new[] { "p1", "p2", "p3", "p4", "p5" })
        {
            _map.Do(new AddParentPayload("x", parent));
        }

        _map.Refused(new AddParentPayload("x", "p6")).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void Deleting_the_home_parent_moves_a_node_to_its_other_parent_with_its_branch()
    {
        _map.WithNodes("location", "location>permit", "permit>form", "location>rent", "opening");
        _map.Do(new AddParentPayload("permit", "opening"));

        var delete = _map.Do(new DeleteNodePayload("location"));

        _map.Node("location").IsDeleted.ShouldBeTrue();
        _map.Node("rent").IsDeleted.ShouldBeTrue();
        _map.Node("permit").IsDeleted.ShouldBeFalse();
        _map.Node("permit").ParentId.ShouldBe("opening");
        _map.Node("permit").ExtraParentIds.ShouldBeNull();
        _map.ChildrenOf("permit").ShouldBe(["form"]);

        _map.Do(Scenario.UndoOf(delete));
        _map.Node("permit").ParentId.ShouldBe("location");
        _map.Node("permit").ExtraParentIds.ShouldBe(["opening"]);
        _map.Node("location").IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public void An_extra_parent_inside_the_deleted_branch_does_not_save_a_node()
    {
        _map.WithNodes("a", "a>b", "a>c");
        _map.Do(new AddParentPayload("c", "b"));

        _map.Do(new DeleteNodePayload("a"));

        _map.Node("c").IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void Deleting_an_extra_parent_drops_it_and_moving_there_makes_it_home()
    {
        _map.WithNodes("a", "b", "c", "x");
        _map.Do(new AddParentPayload("x", "a"));
        _map.Do(new AddParentPayload("x", "b"));

        _map.Do(new DeleteNodePayload("a"));
        _map.Node("x").ExtraParentIds.ShouldBe(["b"]);

        _map.Do(new MoveNodePayload("x", "b"));
        _map.Node("x").ParentId.ShouldBe("b");
        _map.Node("x").ExtraParentIds.ShouldBeNull();
    }

    [Fact]
    public void A_merge_points_extra_parents_to_the_survivor()
    {
        _map.WithNodes("a", "b", "x", "y");
        _map.Do(new AddParentPayload("x", "b"));
        _map.Do(new AddParentPayload("y", "a"));
        _map.Do(new AddParentPayload("y", "b"));

        _map.Do(new MergeNodesPayload(["a", "b"], "A and B"));

        _map.Node("x").ExtraParentIds.ShouldBe(["a"]);
        _map.Node("y").ExtraParentIds.ShouldBe(["a"]);
    }

    [Fact]
    public void Undo_of_an_extra_parent_takes_it_away_again()
    {
        _map.WithNodes("a", "x");
        var added = _map.Do(new AddParentPayload("x", "a"));

        _map.Do(Scenario.UndoOf(added));

        _map.Node("x").ExtraParentIds.ShouldBeNull();
    }
}
