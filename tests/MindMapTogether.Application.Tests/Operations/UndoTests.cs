using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Application.Tests.Operations.EngineFixture;

namespace MindMapTogether.Application.Tests.Operations;

public sealed class UndoTests
{
    private readonly EngineFixture _fixture = new();

    [Fact]
    public async Task Undo_and_redo_work_on_stored_operations()
    {
        var source = new SourceRef(SourceKind.Document, "doc", "Report", null, null, null);
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A", Sources: [source], Tags: ["t"]));
        await _fixture.AppliedAsync(Alice, new AddNodePayload("b", Root, "B", Tags: ["u"]));
        var merge = await _fixture.AppliedAsync(Alice, new MergeNodesPayload(["a", "b"], "AB"));

        var undo = await _fixture.AppliedAsync(Alice, new UndoPayload(merge.Id));
        var undone = await _fixture.StateAsync();
        undone.Nodes["a"].Label.ShouldBe("A");
        undone.Nodes["a"].Tags.ShouldBe(["t"]);
        undone.Nodes["b"].IsDeleted.ShouldBeFalse();

        await _fixture.AppliedAsync(Alice, new UndoPayload(undo.Id));
        var redone = await _fixture.StateAsync();
        redone.Nodes["a"].Label.ShouldBe("AB");
        redone.Nodes["a"].Tags.ShouldBe(["t", "u"]);
        redone.Nodes["b"].IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public async Task Undo_is_limited_to_own_existing_operations()
    {
        var operation = await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        (await _fixture.RejectedAsync(Intent(Bob, new UndoPayload(operation.Id))))
            .ShouldBe(RejectionReason.NotOwnOperation);
        (await _fixture.RejectedAsync(Intent(Alice, new UndoPayload("nowhere"))))
            .ShouldBe(RejectionReason.OperationNotFound);
    }

    [Fact]
    public async Task Undo_ignores_changes_supplied_by_the_caller()
    {
        var add = await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
        await _fixture.AppliedAsync(Alice, new AddNodePayload("b", Root, "B"));
        var victim = (await _fixture.StateAsync()).Nodes["b"];
        var forged = new ChangeSet(
            [new ItemChange<Node>(victim with { Label = "Forged" }, victim)], [], [], null, null);

        await _fixture.AppliedAsync(Alice, new UndoPayload(add.Id, forged));

        var state = await _fixture.StateAsync();
        state.Nodes["a"].IsDeleted.ShouldBeTrue();
        state.Nodes["b"].Label.ShouldBe("B");
    }
}
