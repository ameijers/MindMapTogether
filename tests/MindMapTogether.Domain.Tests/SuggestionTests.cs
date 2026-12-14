using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class SuggestionTests
{
    private readonly Scenario _map = new();

    [Fact]
    public void AcceptSuggestion_makes_a_ghost_real_and_keeps_its_author()
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        _map.Do(new AcceptSuggestionPayload("ghost"));

        _map.Node("ghost").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("ghost").CreatedBy.ShouldBe(Scenario.Explorer);
    }

    [Fact]
    public void AcceptSuggestion_accepts_the_ghosts_above_but_not_below()
    {
        _map.Propose(new AddNodePayload("top", Scenario.Root, "Top"));
        _map.Propose(new AddNodePayload("middle", "top", "Middle"));
        _map.Propose(new AddNodePayload("bottom", "middle", "Bottom"));

        _map.Do(new AcceptSuggestionPayload("middle"));

        _map.Node("top").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("middle").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("bottom").Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public void AcceptSuggestion_accepts_a_link_only_between_accepted_nodes()
    {
        _map.WithNodes("a");
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        _map.Propose(new AddEdgePayload("e", "a", "ghost", RelationType.Supports));

        _map.Refused(new AcceptSuggestionPayload("e")).ShouldBe(RejectionReason.DependsOnProposal);

        _map.Do(new AcceptSuggestionPayload("ghost"));
        _map.Do(new AcceptSuggestionPayload("e"));
        _map.Edge("e").Status.ShouldBe(SuggestionStatus.Accepted);
    }

    [Fact]
    public void Humans_cannot_build_on_a_ghost_before_accepting_it()
    {
        _map.WithNodes("a");
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        _map.Refused(new AddNodePayload("b", "ghost", "B")).ShouldBe(RejectionReason.DependsOnProposal);
        _map.Refused(new MoveNodePayload("a", "ghost")).ShouldBe(RejectionReason.DependsOnProposal);
        _map.Refused(new AddEdgePayload("e", "a", "ghost", RelationType.Supports))
            .ShouldBe(RejectionReason.DependsOnProposal);
    }

    public static TheoryData<OperationPayload, Func<MapState, bool>> ProposedChanges => new()
    {
        { new UpdateNodePayload("a", "New"), state => state.Nodes["a"].Label == "New" },
        { new MoveNodePayload("a", "b"), state => state.Nodes["a"].ParentId == "b" },
        { new DeleteNodePayload("a"), state => state.Nodes["a"].IsDeleted },
        { new DeleteEdgePayload("e"), state => state.Edges["e"].IsDeleted },
        { new MergeNodesPayload(["a", "b"], "AB"), state => state.Nodes["b"].IsDeleted },
        { new SetPriorityPayload("a", Priority.High), state => state.Nodes["a"].Priority == Priority.High },
        { new SetPhasePayload(Phase.Shape), state => state.Phase == Phase.Shape },
    };

    [Theory]
    [MemberData(nameof(ProposedChanges), DisableDiscoveryEnumeration = true)]
    public void A_proposed_change_takes_effect_only_when_accepted(
        OperationPayload payload, Func<MapState, bool> hasEffect)
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Supports));

        var proposal = _map.Propose(payload);
        hasEffect(_map.State).ShouldBeFalse();
        _map.State.ProposedChanges[proposal].Status.ShouldBe(SuggestionStatus.Proposed);

        _map.Do(new AcceptSuggestionPayload(proposal));
        hasEffect(_map.State).ShouldBeTrue();
        _map.State.ProposedChanges[proposal].Status.ShouldBe(SuggestionStatus.Accepted);
    }

    [Fact]
    public void A_proposal_that_is_already_impossible_is_refused()
    {
        _map.WithNodes("a", "a>b");

        _map.RefusedAs(Scenario.Explorer, new MoveNodePayload("a", "b"), SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.WouldCreateCycle);
        _map.RefusedAs(Scenario.Explorer, new DeleteNodePayload("nowhere"), SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public void AcceptSuggestion_refuses_a_proposal_that_no_longer_fits()
    {
        _map.WithNodes("a", "b");
        var proposal = _map.Propose(new MoveNodePayload("a", "b"));
        _map.Do(new MoveNodePayload("b", "a"));

        _map.Refused(new AcceptSuggestionPayload(proposal)).ShouldBe(RejectionReason.SuggestionOutdated);
        _map.State.ProposedChanges[proposal].Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public void RejectSuggestion_takes_the_ghosts_below_and_their_links_along()
    {
        _map.WithNodes("a");
        _map.Propose(new AddNodePayload("top", Scenario.Root, "Top"));
        _map.Propose(new AddNodePayload("bottom", "top", "Bottom"));
        _map.Propose(new AddEdgePayload("e", "a", "bottom", RelationType.Supports));
        var change = _map.Propose(new UpdateNodePayload("bottom", "Better"));

        _map.Do(new RejectSuggestionPayload("top"));

        _map.Node("bottom").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Edge("e").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.State.ProposedChanges[change].Status.ShouldBe(SuggestionStatus.Rejected);
        _map.ChildrenOf(Scenario.Root).ShouldBe(["a"]);
    }

    [Fact]
    public void RejectSuggestion_rejects_links_and_changes()
    {
        _map.WithNodes("a", "b");
        _map.Propose(new AddEdgePayload("e", "a", "b", RelationType.Supports));
        var change = _map.Propose(new UpdateNodePayload("a", "Better"));

        _map.Do(new RejectSuggestionPayload("e"));
        _map.Do(new RejectSuggestionPayload(change));

        _map.Edge("e").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.State.ProposedChanges[change].Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Node("a").Label.ShouldBe("a");
    }

    [Fact]
    public void Only_open_proposals_can_be_accepted_or_rejected()
    {
        _map.WithNodes("a", "b");
        _map.Do(new AddEdgePayload("e", "a", "b", RelationType.Supports));
        _map.Propose(new AddNodePayload("rejected", Scenario.Root, "R"));
        _map.Do(new RejectSuggestionPayload("rejected"));
        _map.Propose(new AddNodePayload("deleted", Scenario.Root, "D"));
        _map.Do(new DeleteNodePayload("deleted"));
        var change = _map.Propose(new UpdateNodePayload("a", "Better"));
        _map.Do(new AcceptSuggestionPayload(change));

        foreach (var id in new[] { "a", "e", "rejected", change })
        {
            _map.Refused(new AcceptSuggestionPayload(id)).ShouldBe(RejectionReason.NotProposed);
            _map.Refused(new RejectSuggestionPayload(id)).ShouldBe(RejectionReason.NotProposed);
        }

        foreach (var id in new[] { "nowhere", "deleted" })
        {
            _map.Refused(new AcceptSuggestionPayload(id)).ShouldBe(RejectionReason.SuggestionNotFound);
            _map.Refused(new RejectSuggestionPayload(id)).ShouldBe(RejectionReason.SuggestionNotFound);
        }
    }

    [Fact]
    public void AcceptRun_accepts_everything_open_from_that_run_only()
    {
        _map.WithNodes("a");
        _map.Propose(new AddNodePayload("z-parent", Scenario.Root, "Parent"));
        _map.Propose(new AddNodePayload("a-child", "z-parent", "Child"));
        _map.Propose(new AddEdgePayload("e", "a", "a-child", RelationType.Supports));
        var change = _map.Propose(new UpdateNodePayload("a", "Better"));
        _map.Propose(new AddNodePayload("turned-down", Scenario.Root, "No"));
        _map.Do(new RejectSuggestionPayload("turned-down"));
        _map.Propose(new AddNodePayload("other", Scenario.Root, "Other"), runId: "run-2");

        _map.Do(new AcceptRunPayload(Scenario.Run));

        _map.Node("a-child").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Edge("e").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("a").Label.ShouldBe("Better");
        _map.State.ProposedChanges[change].Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("turned-down").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Node("other").Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public void AcceptRun_leaves_outdated_proposals_open()
    {
        _map.WithNodes("a", "b");
        var outdated = _map.Propose(new MoveNodePayload("a", "b"));
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        _map.Do(new MoveNodePayload("b", "a"));

        _map.Do(new AcceptRunPayload(Scenario.Run));

        _map.Node("ghost").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.State.ProposedChanges[outdated].Status.ShouldBe(SuggestionStatus.Proposed);
        _map.Refused(new AcceptRunPayload(Scenario.Run)).ShouldBe(RejectionReason.SuggestionOutdated);
    }

    [Fact]
    public void RejectRun_rejects_everything_open_from_that_run_only()
    {
        _map.WithNodes("a", "b");
        _map.Propose(new AddNodePayload("parent", Scenario.Root, "Parent"));
        _map.Propose(new AddNodePayload("child", "parent", "Child"));
        _map.Propose(new AddEdgePayload("e", "a", "b", RelationType.Supports));
        var change = _map.Propose(new UpdateNodePayload("a", "Better"));
        _map.Propose(new AddNodePayload("other", Scenario.Root, "Other"), runId: "run-2");

        _map.Do(new RejectRunPayload(Scenario.Run));

        _map.Node("parent").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Node("child").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Edge("e").Status.ShouldBe(SuggestionStatus.Rejected);
        _map.State.ProposedChanges[change].Status.ShouldBe(SuggestionStatus.Rejected);
        _map.Node("other").Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public void AcceptRun_and_RejectRun_need_open_proposals()
    {
        _map.Refused(new AcceptRunPayload(Scenario.Run)).ShouldBe(RejectionReason.NothingPending);
        _map.Refused(new RejectRunPayload(Scenario.Run)).ShouldBe(RejectionReason.NothingPending);
    }

    [Fact]
    public void A_move_into_a_suggested_group_accepts_that_group_too()
    {
        _map.WithNodes("a", "b");
        _map.Propose(new AddNodePayload("group", Scenario.Root, "Group"));
        var move = _map.Propose(new MoveNodePayload("a", "group"));
        _map.Node("group").Status.ShouldBe(SuggestionStatus.Proposed, "a suggestion changes nothing yet");

        _map.Refused(new MoveNodePayload("b", "group")).ShouldBe(RejectionReason.DependsOnProposal);
        _map.Do(new AcceptSuggestionPayload(move));

        _map.Node("group").Status.ShouldBe(SuggestionStatus.Accepted);
        _map.Node("a").ParentId.ShouldBe("group");
    }

    [Fact]
    public void Moves_into_a_group_are_dropped_when_the_group_is_rejected()
    {
        _map.WithNodes("a");
        _map.Propose(new AddNodePayload("group", Scenario.Root, "Group"));
        var move = _map.Propose(new MoveNodePayload("a", "group"));

        _map.Do(new RejectSuggestionPayload("group"));

        _map.State.ProposedChanges[move].Status.ShouldBe(SuggestionStatus.Rejected);
    }

    [Fact]
    public void Proposals_that_became_pointless_are_counted_but_not_those_that_were_turned_down()
    {
        _map.WithNodes("a", "a>b");
        _map.Propose(new SetPriorityPayload("b", Priority.High));
        _map.Propose(new UpdateNodePayload("a", "Better name"));
        var turnedDown = _map.Propose(new SetPriorityPayload("a", Priority.Low));

        Discarded(_map.Do(new RejectSuggestionPayload(turnedDown))).ShouldBe(0);
        Discarded(_map.Do(new DeleteNodePayload("a"))).ShouldBe(2);

        static int Discarded(AppliedOperation applied) =>
            applied.Changes.CountDiscardedProposals(applied.Operation.Payload);
    }
}
