using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class EdgeAndMergeTests
{
    private readonly Scenario _map = new();

    [Fact]
    public void AddEdge_links_two_nodes()
    {
        _map.WithNodes("a", "b");

        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Contradicts));

        _map.State.FindActiveEdge("e").ShouldNotBeNull().Relation.ShouldBe(RelationType.Contradicts);
    }

    [Fact]
    public void AddEdge_refuses_invalid_links()
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Supports));

        _map.Refused(new AddEdgePayload("f", "a", "a", RelationType.Supports)).ShouldBe(RejectionReason.SelfLink);
        _map.Refused(new AddEdgePayload("f", "a", "x", RelationType.Supports)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new AddEdgePayload("f", "x", "a", RelationType.Supports)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new AddEdgePayload("e", "b", "a", RelationType.Supports)).ShouldBe(RejectionReason.DuplicateId);
        _map.Refused(new AddEdgePayload("f", "a", "b", RelationType.Supports)).ShouldBe(RejectionReason.DuplicateEdge);
        _map.Refused(new AddEdgePayload("f", "a", "b", (RelationType)99)).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void AddEdge_allows_another_relation_or_direction_between_the_same_nodes()
    {
        _map.WithNodes("a", "b");

        _map.Do(new AddEdgePayload("e1", "a", "b", RelationType.Supports));
        _map.Do(new AddEdgePayload("e2", "a", "b", RelationType.DependsOn));
        _map.Do(new AddEdgePayload("e3", "b", "a", RelationType.Supports));
    }

    [Fact]
    public void DeleteEdge_removes_the_link_once()
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Supports));

        _map.Do(new DeleteEdgePayload("e"));

        _map.Edge("e").IsDeleted.ShouldBeTrue();
        _map.Refused(new DeleteEdgePayload("e")).ShouldBe(RejectionReason.EdgeNotFound);
        _map.Do(new AddEdgePayload("e2", "a", "b", RelationType.Supports));
    }

    [Fact]
    public void MergeNodes_keeps_everything_in_the_first_node()
    {
        var source1 = new SourceRef(SourceKind.Document, "d1", "One", null, null, null);
        var source2 = new SourceRef(SourceKind.Web, "d2", "Two", null, null, null);
        _map.Do(new AddNodePayload("a", Scenario.Root, "A", Body: "Text A", Sources: [source1], Tags: ["x"]));
        _map.Do(new AddNodePayload(
            "b", Scenario.Root, "B", Body: "Text B", Sources: [source1, source2], Priority: Priority.High,
            Tags: ["x", "y"]));
        _map.WithNodes("a>a1", "b>b1", "b>b2");

        _map.Do(new MergeNodesPayload(["a", "b"], "Both"));

        var merged = _map.Node("a");
        merged.Label.ShouldBe("Both");
        merged.Body.ShouldBe("Text A\n\nText B");
        merged.Sources.ShouldBe([source1, source2]);
        merged.Tags.ShouldBe(["x", "y"]);
        merged.Priority.ShouldBe(Priority.High);
        _map.Node("b").IsDeleted.ShouldBeTrue();
        _map.ChildrenOf("a").ShouldBe(["a1", "b1", "b2"]);
    }

    [Fact]
    public void MergeNodes_redirects_links_without_self_links_or_duplicates()
    {
        _map.WithNodes("a", "b", "c", "d");
        _map.Do(new AddEdgePayload("between", "a", "b", RelationType.Supports));
        _map.Do(new AddEdgePayload("same", "a", "c", RelationType.Supports));
        _map.Do(new AddEdgePayload("duplicate", "b", "c", RelationType.Supports));
        _map.Do(new AddEdgePayload("moved", "d", "b", RelationType.Supports));

        _map.Do(new MergeNodesPayload(["a", "b"], "AB"));

        _map.Edge("between").IsDeleted.ShouldBeTrue();
        _map.Edge("duplicate").IsDeleted.ShouldBeTrue();
        _map.Edge("same").IsDeleted.ShouldBeFalse();
        _map.State.FindActiveEdge("moved").ShouldNotBeNull().ToId.ShouldBe("a");
    }

    [Fact]
    public void MergeNodes_prefers_an_accepted_link_over_a_proposed_one()
    {
        _map.WithNodes("a", "b", "c");
        _map.Propose(new AddEdgePayload("ghost", "a", "c", RelationType.Supports));
        _map.Do(new AddEdgePayload("real", "b", "c", RelationType.Supports));

        _map.Do(new MergeNodesPayload(["a", "b"], "AB"));

        _map.Edge("ghost").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.State.FindActiveEdge("real").ShouldNotBeNull().FromId.ShouldBe("a");
    }

    [Fact]
    public void MergeNodes_works_when_the_survivor_is_far_below_an_absorbed_node()
    {
        _map.WithNodes("a", "a>x", "x>b", "b>c");

        _map.Do(new MergeNodesPayload(["b", "a"], "AB"));

        _map.ChildrenOf(Scenario.Root).ShouldBe(["b"]);
        _map.ChildrenOf("b").ShouldBe(["c", "x"], ignoreOrder: true);
    }

    [Fact]
    public void MergeNodes_works_when_several_absorbed_nodes_are_above_the_survivor()
    {
        _map.WithNodes("a", "a>x", "x>c", "c>b");

        _map.Do(new MergeNodesPayload(["b", "c", "a"], "ABC"));

        _map.ChildrenOf(Scenario.Root).ShouldBe(["b"]);
        _map.ChildrenOf("b").ShouldBe(["x"]);
    }

    [Fact]
    public void MergeNodes_works_when_an_absorbed_node_is_below_the_survivor()
    {
        _map.WithNodes("a", "a>x", "x>b", "b>c");

        _map.Do(new MergeNodesPayload(["a", "b"], "AB"));

        _map.ChildrenOf("a").ShouldBe(["x", "c"]);
        _map.ChildrenOf("x").ShouldBeEmpty();
    }

    [Fact]
    public void MergeNodes_refuses_invalid_merges()
    {
        _map.WithNodes("a", "b");
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        _map.Refused(new MergeNodesPayload(["a"], "A")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new MergeNodesPayload(["a", "a"], "A")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new MergeNodesPayload(["a", "b"], "")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new MergeNodesPayload(["a", "x"], "A")).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new MergeNodesPayload(["a", Scenario.Root], "A")).ShouldBe(RejectionReason.RootNodeProtected);
        _map.Refused(new MergeNodesPayload([Scenario.Root, "a"], "A")).ShouldBe(RejectionReason.RootNodeProtected);
        _map.Refused(new MergeNodesPayload(["a", "ghost"], "A")).ShouldBe(RejectionReason.DependsOnProposal);
    }
}
