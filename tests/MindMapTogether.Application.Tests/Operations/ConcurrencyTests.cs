using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Application.Tests.Operations.EngineFixture;

namespace MindMapTogether.Application.Tests.Operations;

public sealed class ConcurrencyTests
{
    private readonly EngineFixture _fixture = new();

    [Fact]
    public async Task Changes_to_different_fields_from_the_same_version_both_survive()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        await _fixture.AppliedAsync(Intent(Alice, new UpdateNodePayload("a", Label: "New"), baseVersion: 1));
        await _fixture.AppliedAsync(Intent(Bob, new UpdateNodePayload("a", Body: "Text"), baseVersion: 1));

        var node = (await _fixture.StateAsync()).Nodes["a"];
        node.Label.ShouldBe("New");
        node.Body.ShouldBe("Text");
    }

    [Fact]
    public async Task Last_change_to_the_same_field_wins()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        await _fixture.AppliedAsync(Intent(Alice, new UpdateNodePayload("a", Label: "First"), baseVersion: 1));
        await _fixture.AppliedAsync(Intent(Bob, new UpdateNodePayload("a", Label: "Second"), baseVersion: 1));

        (await _fixture.StateAsync()).Nodes["a"].Label.ShouldBe("Second");
    }

    [Fact]
    public async Task Structural_conflict_is_refused()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
        await _fixture.AppliedAsync(Alice, new AddNodePayload("b", Root, "B"));

        await _fixture.AppliedAsync(Intent(Alice, new MoveNodePayload("a", "b"), baseVersion: 2));
        (await _fixture.RejectedAsync(Intent(Bob, new MoveNodePayload("b", "a"), baseVersion: 2)))
            .ShouldBe(RejectionReason.WouldCreateCycle);

        await _fixture.AppliedAsync(Intent(Alice, new DeleteNodePayload("a"), baseVersion: 2));
        (await _fixture.RejectedAsync(Intent(Bob, new MoveNodePayload("a", Root), baseVersion: 2)))
            .ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public async Task Intent_is_checked_again_when_somebody_else_saves_first()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
        InterruptOnce(Intent(Bob, new DeleteNodePayload("a")));

        // Was valid when the engine started on it.
        (await _fixture.RejectedAsync(Intent(Alice, new UpdateNodePayload("a", "New"))))
            .ShouldBe(RejectionReason.NodeNotFound);
    }

    [Fact]
    public async Task Intent_gets_the_next_number_when_somebody_else_saves_first()
    {
        InterruptOnce(Intent(Bob, new AddNodePayload("b", Root, "B")));

        var operation = await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        operation.Seq.ShouldBe(2);
        (await _fixture.StateAsync()).Nodes.Keys.ShouldBe([Root, "a", "b"], ignoreOrder: true);
    }

    [Fact]
    public async Task Same_intent_sent_twice_at_the_same_time_is_applied_once()
    {
        var intent = Intent(Alice, new AddNodePayload("a", Root, "A")) with { ClientOpId = "c1" };
        InterruptOnce(intent);

        await _fixture.AppliedAsync(intent);

        (await _fixture.LogAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Parallel_submissions_all_land_without_gaps()
    {
        // With as many submissions as attempts, everybody succeeds even in the worst case.
        var operations = await Task.WhenAll(Enumerable.Range(0, OperationEngine.MaxAttempts).Select(i =>
            Task.Run(() => _fixture.AppliedAsync(i % 2 == 0 ? Alice : Bob, new AddNodePayload($"n{i}", Root, "N")))));

        var expected = Enumerable.Range(1, OperationEngine.MaxAttempts).Select(i => (long)i).ToList();
        operations.Select(operation => operation.Seq).Order().ShouldBe(expected);
        (await _fixture.LogAsync()).Select(entry => entry.Operation.Seq).ShouldBe(expected);

        var state = await _fixture.StateAsync();
        state.ChildrenOf(Root).Count.ShouldBe(OperationEngine.MaxAttempts);
        MapInvariants.FindViolations(state).ShouldBeEmpty();
    }

    [Fact]
    public async Task Engine_gives_up_after_too_many_conflicts()
    {
        var interruptions = 0;
        _fixture.Store.BeforeAppend = async () =>
        {
            // The nested submission saves without being interrupted itself.
            var interrupt = _fixture.Store.BeforeAppend;
            _fixture.Store.BeforeAppend = null;
            await _fixture.AppliedAsync(Bob, new AddNodePayload($"b{interruptions++}", Root, "B"));
            _fixture.Store.BeforeAppend = interrupt;
        };

        (await _fixture.RejectedAsync(Intent(Alice, new AddNodePayload("a", Root, "A"))))
            .ShouldBe(RejectionReason.ConcurrencyConflict);

        interruptions.ShouldBe(OperationEngine.MaxAttempts);
        (await _fixture.StateAsync()).Nodes.ShouldNotContainKey("a");
    }

    private void InterruptOnce(OperationIntent other) => _fixture.Store.BeforeAppend = async () =>
    {
        _fixture.Store.BeforeAppend = null;
        await _fixture.AppliedAsync(other);
    };
}
