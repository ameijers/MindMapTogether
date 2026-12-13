using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class NodeOperationTests
{
    private static readonly SourceRef Source = new(SourceKind.Document, "doc", "Report", "p. 2", "quote", null);

    private readonly Scenario _map = new();

    [Fact]
    public void AddNode_puts_the_node_on_the_map()
    {
        _map.Do(new AddNodePayload(
            "a", Scenario.Root, "  Pricing ", NodeType.Risk, "Too high?", [Source], Priority.High, ["money"]));

        var node = _map.Node("a");
        node.ShouldSatisfyAllConditions(
            () => node.ParentId.ShouldBe(Scenario.Root),
            () => node.Label.ShouldBe("Pricing"),
            () => node.Body.ShouldBe("Too high?"),
            () => node.Type.ShouldBe(NodeType.Risk),
            () => node.Status.ShouldBe(SuggestionStatus.Accepted),
            () => node.CreatedBy.ShouldBe(Scenario.Alice),
            () => node.Sources.ShouldBe([Source]),
            () => node.Priority.ShouldBe(Priority.High),
            () => node.Tags.ShouldBe(["money"]));
    }

    [Fact]
    public void AddNode_places_the_node_last_or_before_a_sibling()
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddNodePayload("first", Scenario.Root, "First", BeforeNodeId: "a"));
        _map.Do(new AddNodePayload("middle", Scenario.Root, "Middle", BeforeNodeId: "b"));
        _map.Do(new AddNodePayload("last", Scenario.Root, "Last", BeforeNodeId: "no-longer-there"));

        _map.ChildrenOf(Scenario.Root).ShouldBe(["first", "a", "middle", "b", "last"]);
    }

    [Fact]
    public void AddNode_keeps_the_order_when_the_space_between_siblings_runs_out()
    {
        _map.WithNodes("a", "z");
        var expected = new List<string> { "a" };
        for (var i = 0; i < 30; i++)
        {
            _map.Do(new AddNodePayload($"n{i}", Scenario.Root, "N", BeforeNodeId: "z"));
            expected.Add($"n{i}");
        }

        _map.ChildrenOf(Scenario.Root).ShouldBe([.. expected, "z"]);
    }

    [Fact]
    public void AddNode_needs_an_existing_parent()
    {
        _map.Refused(new AddNodePayload("a", "nowhere", "A")).ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public void AddNode_needs_an_id_that_was_never_used()
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Supports));
        _map.Do(new DeleteNodePayload("a"));

        _map.Refused(new AddNodePayload("a", Scenario.Root, "A")).ShouldBe(RejectionReason.DuplicateId);
        _map.Refused(new AddNodePayload("e", Scenario.Root, "E")).ShouldBe(RejectionReason.DuplicateId);
    }

    [Fact]
    public void AddNode_refuses_invalid_content()
    {
        var tooLong = new string('x', PayloadLimits.MaxTextLength + 1);
        OperationPayload[] invalid =
        [
            new AddNodePayload(" ", Scenario.Root, "A"),
            new AddNodePayload(new string('x', PayloadLimits.MaxIdLength + 1), Scenario.Root, "A"),
            new AddNodePayload("a", Scenario.Root, " "),
            new AddNodePayload("a", Scenario.Root, new string('x', PayloadLimits.MaxLabelLength + 1)),
            new AddNodePayload("a", Scenario.Root, "A", (NodeType)99),
            new AddNodePayload("a", Scenario.Root, "A", Body: tooLong),
            new AddNodePayload("a", Scenario.Root, "A", Priority: (Priority)99),
            new AddNodePayload("a", Scenario.Root, "A", Tags: [""]),
            new AddNodePayload(
                "a", Scenario.Root, "A", Sources: [.. Enumerable.Repeat(Source, PayloadLimits.MaxListItems + 1)]),
        ];

        invalid.ShouldAllBe(payload => _map.Refused(payload) == RejectionReason.InvalidPayload);
    }

    [Fact]
    public void UpdateNode_changes_only_the_given_fields()
    {
        _map.Do(new AddNodePayload("a", Scenario.Root, "A", NodeType.Question, "Body", [Source], Tags: ["t"]));

        _map.Do(new UpdateNodePayload("a", Label: "New"));

        _map.Node("a").Label.ShouldBe("New");
        _map.Node("a").Body.ShouldBe("Body");
        _map.Node("a").Type.ShouldBe(NodeType.Question);
        _map.Node("a").Sources.ShouldBe([Source]);
        _map.Node("a").Tags.ShouldBe(["t"]);
    }

    [Fact]
    public void UpdateNode_can_change_every_field_and_clear_the_body()
    {
        _map.WithNodes("a");
        _map.Do(new UpdateNodePayload("a", "New", "Body", NodeType.Decision, [Source], ["t"]));
        _map.Node("a").Body.ShouldBe("Body");

        _map.Do(new UpdateNodePayload("a", Body: ""));

        _map.Node("a").Body.ShouldBeNull();
        _map.Node("a").Type.ShouldBe(NodeType.Decision);
        _map.Node("a").Sources.ShouldBe([Source]);
        _map.Node("a").Tags.ShouldBe(["t"]);
    }

    [Fact]
    public void UpdateNode_can_edit_a_ghost_without_accepting_it()
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        _map.Do(new UpdateNodePayload("ghost", Label: "Better"));

        _map.Node("ghost").Label.ShouldBe("Better");
        _map.Node("ghost").Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public void UpdateNode_refuses_missing_nodes_and_invalid_content()
    {
        _map.WithNodes("a");

        _map.Refused(new UpdateNodePayload("nowhere", "A")).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new UpdateNodePayload("a")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new UpdateNodePayload("a", Label: "")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new UpdateNodePayload("a", NodeType: (NodeType)99)).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void MoveNode_takes_the_branch_along()
    {
        _map.WithNodes("a", "a>b", "c");

        _map.Do(new MoveNodePayload("a", "c"));

        _map.ChildrenOf("c").ShouldBe(["a"]);
        _map.ChildrenOf("a").ShouldBe(["b"]);
    }

    [Fact]
    public void MoveNode_can_reorder_siblings()
    {
        _map.WithNodes("a", "b", "c");

        _map.Do(new MoveNodePayload("c", Scenario.Root, BeforeNodeId: "a"));
        _map.ChildrenOf(Scenario.Root).ShouldBe(["c", "a", "b"]);

        _map.Do(new MoveNodePayload("c", Scenario.Root));
        _map.ChildrenOf(Scenario.Root).ShouldBe(["a", "b", "c"]);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData("c")]
    public void MoveNode_cannot_create_a_cycle(string newParentId)
    {
        _map.WithNodes("a", "a>b", "b>c");

        _map.Refused(new MoveNodePayload("a", newParentId)).ShouldBe(RejectionReason.WouldCreateCycle);
    }

    [Fact]
    public void MoveNode_refuses_the_root_and_missing_nodes()
    {
        _map.WithNodes("a");

        _map.Refused(new MoveNodePayload(Scenario.Root, "a")).ShouldBe(RejectionReason.RootNodeProtected);
        _map.Refused(new MoveNodePayload("nowhere", "a")).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new MoveNodePayload("a", "nowhere")).ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public void SetNodePosition_sets_and_clears_the_position()
    {
        _map.WithNodes("a");

        _map.Do(new SetNodePositionPayload("a", new Position(10, -5.5)));
        _map.Node("a").ManualPosition.ShouldBe(new Position(10, -5.5));

        _map.Do(new SetNodePositionPayload("a", null));
        _map.Node("a").ManualPosition.ShouldBeNull();
    }

    [Fact]
    public void SetNodePosition_refuses_missing_nodes_and_impossible_positions()
    {
        _map.WithNodes("a");

        _map.Refused(new SetNodePositionPayload("nowhere", null)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new SetNodePositionPayload("a", new Position(double.NaN, 0)))
            .ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void DeleteNode_removes_the_branch_with_its_links_and_proposals()
    {
        _map.WithNodes("a", "a>b", "c");
        _map.Do(new AddEdgePayload("e", "b", "c", RelationType.DependsOn));
        _map.Propose(new AddNodePayload("ghost", "b", "Ghost"));
        var proposal = _map.Propose(new UpdateNodePayload("b", "Better"));

        _map.Do(new DeleteNodePayload("a"));

        _map.ChildrenOf(Scenario.Root).ShouldBe(["c"]);
        _map.Node("b").IsDeleted.ShouldBeTrue();
        _map.Node("ghost").IsDeleted.ShouldBeTrue();
        _map.Edge("e").IsDeleted.ShouldBeTrue();
        _map.State.ProposedChanges[proposal].Status.ShouldBe(SuggestionStatus.Rejected);
    }

    [Fact]
    public void DeleteNode_refuses_the_root_and_nodes_that_are_gone()
    {
        _map.WithNodes("a");
        _map.Do(new DeleteNodePayload("a"));

        _map.Refused(new DeleteNodePayload(Scenario.Root)).ShouldBe(RejectionReason.RootNodeProtected);
        _map.Refused(new DeleteNodePayload("a")).ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public void SetPriority_sets_and_clears_the_priority()
    {
        _map.WithNodes("a");

        _map.Do(new SetPriorityPayload("a", Priority.High));
        _map.Node("a").Priority.ShouldBe(Priority.High);

        _map.Do(new SetPriorityPayload("a", null));
        _map.Node("a").Priority.ShouldBeNull();
    }

    [Fact]
    public void SetPriority_refuses_missing_nodes_and_unknown_priorities()
    {
        _map.WithNodes("a");

        _map.Refused(new SetPriorityPayload("nowhere", Priority.Low)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new SetPriorityPayload("a", (Priority)99)).ShouldBe(RejectionReason.InvalidPayload);
    }
}
