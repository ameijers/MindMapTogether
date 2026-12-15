using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Domain.Tests;

public sealed class AgentRuleTests
{
    private static readonly AgentRun AutoAcceptRun = new(
        Scenario.Run, "tenant", "map", RunMode.Autopilot, 3, 0, 1m, 0m, AcceptancePolicy.AutoAcceptLowRisk,
        null, RunStatus.Running, "alice", DateTimeOffset.UnixEpoch, null);

    private readonly Scenario _map = new Scenario().WithNodes("a", "b");

    public static TheoryData<OperationPayload> DirectChanges =>
    [
        new AddNodePayload("n", Scenario.Root, "N"),
        new UpdateNodePayload("a", "New"),
        new MoveNodePayload("a", "b"),
        new DeleteNodePayload("a"),
        new AddEdgePayload("e", "a", "b", RelationType.Supports),
        new DeleteEdgePayload("e"),
        new MergeNodesPayload(["a", "b"], "AB"),
        new SetPriorityPayload("a", Priority.High),
        new SetPhasePayload(Phase.Shape),
    ];

    public static TheoryData<OperationPayload> HumanOnly =>
    [
        new SetNodePositionPayload("a", null),
        new AcceptSuggestionPayload("ghost"),
        new RejectSuggestionPayload("ghost"),
        new AcceptRunPayload(Scenario.Run),
        new RejectRunPayload(Scenario.Run),
        new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "1", "Idea"),
        new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, "1"),
        new UndoPayload("op-1"),
        new AddNodesPayload(Scenario.Root, [new NewNode("x", null, "X")]),
        new SetTaskPayload("a", null),
        new SetStylePayload("a", new NodeStyle(NodeColor.Red, null, null)),
        new SetGroupPayload("root", "g", "Group", NodeColor.Red, ["a"]),
        new DeleteGroupPayload("root", "g"),
        new AddParentPayload("a", "root"),
        new RemoveParentPayload("a", "root"),
    ];

    [Theory]
    [MemberData(nameof(DirectChanges), DisableDiscoveryEnumeration = true)]
    public void Agents_propose_and_cannot_change_the_map_directly(OperationPayload payload)
    {
        SuggestionPolicy.Decide(_map.State, Scenario.Explorer, payload, run: null).ShouldBe(SuggestionStatus.Proposed);
        _map.RefusedAs(Scenario.Explorer, payload).ShouldBe(RejectionReason.MustBeProposed);
    }

    [Theory]
    [MemberData(nameof(DirectChanges), DisableDiscoveryEnumeration = true)]
    public void Humans_change_the_map_directly(OperationPayload payload)
    {
        SuggestionPolicy.Decide(_map.State, Scenario.Alice, payload, run: null).ShouldBe(SuggestionStatus.Accepted);
        _map.RefusedAs(Scenario.Alice, payload, SuggestionStatus.Proposed).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Theory]
    [MemberData(nameof(HumanOnly), DisableDiscoveryEnumeration = true)]
    public void Some_operations_are_for_humans_only(OperationPayload payload)
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        _map.RefusedAs(Scenario.Explorer, payload, SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.ActorNotAllowed);
        _map.RefusedAs(Scenario.Explorer, payload).ShouldBe(RejectionReason.ActorNotAllowed);
        _map.RefusedAs(Scenario.App, payload).ShouldBe(RejectionReason.ActorNotAllowed);
    }

    [Fact]
    public void Every_operation_type_is_covered_by_the_agent_tests()
    {
        // UpdateOutcome is the exception, tested below.
        DirectChanges.Concat(HumanOnly)
            .Select(row => row.Data.Type)
            .Append(OperationType.UpdateOutcome)
            .ShouldBe(Enum.GetValues<OperationType>(), ignoreOrder: true);
    }

    [Fact]
    public void Agents_update_the_outcome_directly()
    {
        var payload = new UpdateOutcomePayload(Summary: "So far so good");

        SuggestionPolicy.Decide(_map.State, Scenario.Explorer, payload, run: null).ShouldBe(SuggestionStatus.Accepted);
        _map.DoAs(Scenario.Explorer, payload);

        _map.State.Outcome.Summary.ShouldBe("So far so good");
    }

    [Theory]
    [InlineData(NodeType.Idea, SuggestionStatus.Accepted)]
    [InlineData(NodeType.Question, SuggestionStatus.Accepted)]
    [InlineData(NodeType.Risk, SuggestionStatus.Accepted)]
    [InlineData(NodeType.Evidence, SuggestionStatus.Accepted)]
    [InlineData(NodeType.Decision, SuggestionStatus.Proposed)]
    [InlineData(NodeType.Action, SuggestionStatus.Proposed)]
    public void Auto_accept_covers_low_risk_nodes_only(NodeType type, SuggestionStatus expected)
    {
        var payload = new AddNodePayload("n", Scenario.Root, "N", type);

        var status = SuggestionPolicy.Decide(_map.State, Scenario.Explorer, payload, AutoAcceptRun);

        status.ShouldBe(expected);
        _map.Apply(Scenario.Explorer, payload, status, Scenario.Run);
        _map.Node("n").Status.ShouldBe(expected);
    }

    [Theory]
    [InlineData(NodeType.Decision)]
    [InlineData(NodeType.Action)]
    public void Other_nodes_cannot_be_accepted_by_an_agent_even_in_a_run(NodeType type)
    {
        _map.RefusedAs(
                Scenario.Explorer, new AddNodePayload("n", Scenario.Root, "N", type), runId: Scenario.Run)
            .ShouldBe(RejectionReason.MustBeProposed);
    }

    [Theory]
    [MemberData(nameof(DirectChanges), DisableDiscoveryEnumeration = true)]
    public void Auto_accept_covers_no_other_operation_than_AddNode(OperationPayload payload)
    {
        var expected = payload is AddNodePayload ? SuggestionStatus.Accepted : SuggestionStatus.Proposed;

        SuggestionPolicy.Decide(_map.State, Scenario.Explorer, payload, AutoAcceptRun).ShouldBe(expected);
    }

    [Fact]
    public void Auto_accept_needs_a_running_autopilot_run_with_that_policy()
    {
        var payload = new AddNodePayload("n", Scenario.Root, "N");
        AgentRun[] others =
        [
            AutoAcceptRun with { Policy = AcceptancePolicy.ReviewAtCheckpoint },
            AutoAcceptRun with { Mode = RunMode.Interactive },
            AutoAcceptRun with { Status = RunStatus.Stopped },
        ];

        others.ShouldAllBe(run =>
            SuggestionPolicy.Decide(_map.State, Scenario.Explorer, payload, run) == SuggestionStatus.Proposed);
    }

    [Fact]
    public void Auto_accept_keeps_a_node_under_a_ghost_as_a_proposal()
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));

        SuggestionPolicy.Decide(
                _map.State, Scenario.Explorer, new AddNodePayload("n", "ghost", "N"), AutoAcceptRun)
            .ShouldBe(SuggestionStatus.Proposed);
    }
}
