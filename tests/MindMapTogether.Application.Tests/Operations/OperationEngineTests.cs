using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Application.Tests.Operations.EngineFixture;

namespace MindMapTogether.Application.Tests.Operations;

public sealed class OperationEngineTests
{
    private readonly EngineFixture _fixture = new();

    [Fact]
    public async Task Applied_operation_is_numbered_logged_and_saved_with_the_new_state()
    {
        var first = await _fixture.AppliedAsync(
            Intent(Alice, new AddNodePayload("a", Root, "A")) with { ClientOpId = "c1" });
        var second = await _fixture.AppliedAsync(Alice, new UpdateNodePayload("a", "New"));

        first.Seq.ShouldBe(1);
        first.ClientOpId.ShouldBe("c1");
        first.Status.ShouldBe(SuggestionStatus.Accepted);
        second.Seq.ShouldBe(2);

        var state = await _fixture.StateAsync();
        state.Version.ShouldBe(2);
        state.Nodes["a"].Label.ShouldBe("New");
        (await _fixture.LogAsync()).Select(entry => entry.Operation.Id).ShouldBe([first.Id, second.Id]);
    }

    [Fact]
    public async Task Broken_rule_gives_its_reason_and_saves_nothing()
    {
        (await _fixture.RejectedAsync(Intent(Alice, new DeleteNodePayload(Root))))
            .ShouldBe(RejectionReason.RootNodeProtected);

        (await _fixture.LogAsync()).ShouldBeEmpty();
        (await _fixture.StateAsync()).Version.ShouldBe(0);
    }

    [Fact]
    public async Task Actor_without_edit_permission_is_refused()
    {
        _fixture.Authorization.BlockedActorIds.Add(Bob.Id);

        (await _fixture.RejectedAsync(Intent(Bob, new AddNodePayload("a", Root, "A"))))
            .ShouldBe(RejectionReason.Forbidden);

        _fixture.Authorization.Requested.ShouldBe([MapAccess.Edit]);
        (await _fixture.LogAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Operation_that_is_too_large_to_save_is_refused_without_trying_again()
    {
        _fixture.Store.IsFull = true;

        (await _fixture.RejectedAsync(Intent(Alice, new AddNodePayload("a", Root, "A"))))
            .ShouldBe(RejectionReason.OperationTooLarge);

        _fixture.Store.AppendAttempts.ShouldBe(1);
        (await _fixture.StateAsync()).Version.ShouldBe(0);
    }

    [Fact]
    public async Task Unknown_map_is_refused()
    {
        (await _fixture.RejectedAsync(Intent(Alice, new DeleteNodePayload("a")) with { MapId = "nowhere" }))
            .ShouldBe(RejectionReason.MapNotFound);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Version_that_does_not_exist_is_refused(long baseVersion)
    {
        (await _fixture.RejectedAsync(Intent(Alice, new AddNodePayload("a", Root, "A"), baseVersion)))
            .ShouldBe(RejectionReason.InvalidBaseVersion);
    }

    [Fact]
    public async Task Resending_an_operation_gives_the_first_result_and_applies_it_once()
    {
        var intent = Intent(Alice, new AddNodePayload("a", Root, "A")) with { ClientOpId = "c1" };

        var first = await _fixture.AppliedAsync(intent);
        var again = await _fixture.AppliedAsync(intent);

        again.Id.ShouldBe(first.Id);
        (await _fixture.LogAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Client_operation_ids_of_different_people_do_not_clash()
    {
        await _fixture.AppliedAsync(Intent(Alice, new AddNodePayload("a", Root, "A")) with { ClientOpId = "c1" });
        await _fixture.AppliedAsync(Intent(Bob, new AddNodePayload("b", Root, "B")) with { ClientOpId = "c1" });

        (await _fixture.LogAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Unusable_client_operation_id_is_refused()
    {
        var intent = Intent(Alice, new AddNodePayload("a", Root, "A"));

        (await _fixture.RejectedAsync(intent with { ClientOpId = "" })).ShouldBe(RejectionReason.InvalidPayload);
        (await _fixture.RejectedAsync(intent with { ClientOpId = new string('x', 101) }))
            .ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public async Task Agent_operation_becomes_a_proposal_until_a_human_accepts_it()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
        var proposal = await _fixture.AppliedAsync(Explorer, new UpdateNodePayload("a", "Better"));

        proposal.Status.ShouldBe(SuggestionStatus.Proposed);
        (await _fixture.StateAsync()).Nodes["a"].Label.ShouldBe("A");

        await _fixture.AppliedAsync(Alice, new AcceptSuggestionPayload(proposal.Id));
        (await _fixture.StateAsync()).Nodes["a"].Label.ShouldBe("Better");
    }

    [Theory]
    [InlineData(AcceptancePolicy.AutoAcceptLowRisk, SuggestionStatus.Accepted)]
    [InlineData(AcceptancePolicy.ReviewAtCheckpoint, SuggestionStatus.Proposed)]
    public async Task Policy_of_the_stored_run_decides_about_auto_accept(
        AcceptancePolicy policy, SuggestionStatus expected)
    {
        var run = _fixture.SaveRun(policy);

        var operation = await _fixture.AppliedAsync(Explorer, new AddNodePayload("a", Root, "A"), run.Id);

        operation.Status.ShouldBe(expected);
        var node = (await _fixture.StateAsync()).Nodes["a"];
        node.Status.ShouldBe(expected);
        node.RunId.ShouldBe(run.Id);
    }

    [Theory]
    [InlineData(RunStatus.Completed)]
    [InlineData(RunStatus.Stopped)]
    [InlineData(RunStatus.BudgetReached)]
    [InlineData(RunStatus.Failed)]
    public async Task Agent_cannot_work_in_a_run_that_has_ended(RunStatus status)
    {
        var run = _fixture.SaveRun(status: status);

        (await _fixture.RejectedAsync(Intent(Explorer, new AddNodePayload("a", Root, "A")) with { RunId = run.Id }))
            .ShouldBe(RejectionReason.RunNotActive);
    }

    [Fact]
    public async Task Run_must_exist_and_belongs_to_agents()
    {
        var intent = Intent(Explorer, new AddNodePayload("a", Root, "A")) with { RunId = "run-1" };
        (await _fixture.RejectedAsync(intent)).ShouldBe(RejectionReason.RunNotActive);

        _fixture.SaveRun();
        (await _fixture.RejectedAsync(intent with { Actor = Alice })).ShouldBe(RejectionReason.ActorNotAllowed);
    }
}
