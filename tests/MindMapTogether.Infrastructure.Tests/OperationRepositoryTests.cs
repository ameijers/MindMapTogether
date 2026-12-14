using System.Text.Json;
using Microsoft.Azure.Cosmos;
using MindMapTogether.Application;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Infrastructure.Cosmos;
using static MindMapTogether.Infrastructure.Tests.TestMap;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class OperationRepositoryTests(CosmosFixture cosmos)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stored_snapshot_is_the_same_as_replaying_the_stored_log()
    {
        var map = await CreateAsync(cosmos);
        var start = await StateAsync(map);

        // One of every kind of change, by people and agents, so that every type goes through the database.
        await map.AppliedAsync(Alice, new AddNodePayload(
            "a", Root, "A", NodeType.Evidence, "Body", [new SourceRef(SourceKind.Web, "d", "T", null, "S", "u")],
            Priority.High, ["tag"]));
        await map.AppliedAsync(Bob, new AddNodePayload("b", Root, "B"));
        await map.AppliedAsync(Alice, new AddNodePayload("c", "a", "C"));
        await map.AppliedAsync(Alice, new UpdateNodePayload("b", "B2", "Text"));
        await map.AppliedAsync(Alice, new MoveNodePayload("c", "b"));
        await map.AppliedAsync(Alice, new SetNodePositionPayload("c", new Position(1.5, -2.25)));
        await map.AppliedAsync(Alice, new AddEdgePayload("e", "a", "b", RelationType.Supports));
        var change = await map.AppliedAsync(Explorer, new UpdateNodePayload("b", "Proposed label"));
        await map.AppliedAsync(Explorer, new AddNodePayload("ghost", "a", "Ghost"));
        await map.AppliedAsync(Alice, new AcceptSuggestionPayload(change.Id));
        await map.AppliedAsync(Alice, new RejectSuggestionPayload("ghost"));
        await map.AppliedAsync(Alice, new SetPhasePayload(Phase.Converge));
        await map.AppliedAsync(Explorer, new UpdateOutcomePayload("Summary", [new OutcomeItem("k", "Key")]));
        await map.AppliedAsync(Alice, new SetOutcomeItemPayload(
            OutcomeSection.NextSteps, "n", "Next", Owner: "Bob", DueDate: new DateOnly(2026, 5, 1)));
        await map.AppliedAsync(Alice, new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, "k"));
        var merge = await map.AppliedAsync(Alice, new MergeNodesPayload(["a", "b"], "AB"));
        await map.AppliedAsync(Alice, new UndoPayload(merge.Id));
        await map.AppliedAsync(Alice, new DeleteNodePayload("c"));

        var log = await cosmos.Operations.GetSinceAsync(map.TenantId, map.MapId, 0, 100, Cancel);
        log.Select(entry => entry.Operation.Seq).ShouldBe(Enumerable.Range(1, 18).Select(number => (long)number));

        var replayed = log.Aggregate(
            start, (state, entry) => state.Apply(entry.Operation).ShouldBeOfType<OperationResult.Applied>().State);
        ToText(await StateAsync(map)).ShouldBe(ToText(replayed));
    }

    [Fact]
    public async Task Log_can_be_read_from_a_version_in_pages()
    {
        var map = await CreateAsync(cosmos);
        for (var i = 1; i <= 12; i++)
        {
            await map.AppliedAsync(Alice, new AddNodePayload($"n{i}", Root, $"Node {i}"));
        }

        // Also proves that 10, 11 and 12 come after 9.
        (await cosmos.Operations.GetSinceAsync(map.TenantId, map.MapId, 7, 4, Cancel))
            .Select(entry => entry.Operation.Seq).ShouldBe([8, 9, 10, 11]);
        (await cosmos.Operations.GetSinceAsync(map.TenantId, map.MapId, 12, 4, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Operation_is_found_by_its_id_and_by_the_id_of_its_sender()
    {
        var map = await CreateAsync(cosmos);
        var operation = await map.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"), "c1");
        await map.AppliedAsync(Bob, new AddNodePayload("b", Root, "B"), "c2");

        (await cosmos.Operations.FindAsync(map.TenantId, map.MapId, operation.Id, Cancel))
            .ShouldNotBeNull().Operation.ClientOpId.ShouldBe("c1");
        (await cosmos.Operations.FindByClientOpIdAsync(map.TenantId, map.MapId, Alice, "c1", Cancel))
            .ShouldNotBeNull().Operation.Id.ShouldBe(operation.Id);
        (await cosmos.Operations.FindByClientOpIdAsync(map.TenantId, map.MapId, Bob, "c1", Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Resending_applies_an_operation_once()
    {
        var map = await CreateAsync(cosmos);
        var payload = new AddNodePayload("a", Root, "A");

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => map.AppliedAsync(Alice, payload, "c1")));

        results.Select(operation => operation.Id).Distinct().ShouldHaveSingleItem();
        (await StateAsync(map)).Version.ShouldBe(1);
    }

    [Fact]
    public async Task Writers_at_the_same_time_give_one_log_without_gaps()
    {
        const int Writers = 6;
        var map = await CreateAsync(cosmos);

        var operations = await Task.WhenAll(Enumerable.Range(1, Writers).Select(number =>
            map.AppliedAsync(number % 2 == 0 ? Alice : Bob, new AddNodePayload($"n{number}", Root, $"Node {number}"))));

        operations.Select(operation => operation.Seq).Order()
            .ShouldBe(Enumerable.Range(1, Writers).Select(number => (long)number));
        var state = await StateAsync(map);
        state.Version.ShouldBe(Writers);
        state.Nodes.Count.ShouldBe(Writers + 1);
        MapInvariants.FindViolations(state).ShouldBeEmpty();
    }

    [Fact]
    public async Task Readers_never_see_half_an_operation()
    {
        var map = await CreateAsync(cosmos);
        for (var i = 0; i < 40; i++)
        {
            await map.AppliedAsync(Alice, new AddNodePayload($"n{i}", i == 0 ? Root : "n0", $"Node {i}"));
        }

        using var done = new CancellationTokenSource();
        var reader = Task.Run(
            async () =>
            {
                while (!done.IsCancellationRequested)
                {
                    // Deleting "n0" changes 40 nodes in many documents. Anything in between is invalid.
                    var state = await StateAsync(map);
                    MapInvariants.FindViolations(state).ShouldBeEmpty();
                    state.Nodes.Values.Count(node => node.IsActive()).ShouldBeOneOf(1, 41);
                }
            },
            Cancel);

        for (var i = 0; i < 10; i++)
        {
            var delete = await map.AppliedAsync(Alice, new DeleteNodePayload("n0"));
            await map.AppliedAsync(Alice, new UndoPayload(delete.Id));
        }

        await done.CancelAsync();
        await reader;
    }

    [Fact]
    public async Task Failed_save_leaves_nothing_behind()
    {
        var map = await CreateAsync(cosmos);
        var old = await StateAsync(map);
        await map.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
        var before = ToText(await StateAsync(map));

        // Based on the old state, so the sequence number is already taken.
        var (entry, next) = Prepare(old, new AddNodePayload("late", Root, "Late"));
        (await cosmos.Operations.TryAppendAsync(map.TenantId, entry, next, Cancel)).ShouldBe(AppendResult.Conflict);

        // Passes the first check, but the number is taken: the database has to undo the whole batch.
        var key = CosmosContainers.MapKey(map.TenantId, map.MapId);
        var current = await StateAsync(map);
        var (second, secondState) = Prepare(current, new AddNodePayload("b", Root, "B"));
        await cosmos.Containers.MapContent.CreateItemAsync(
            new OperationDocument(
                OperationDocument.DocumentId(2), map.TenantId, map.MapId, "blocker", 2, "x", null, ActorKind.System,
                "x", second),
            key,
            cancellationToken: Cancel);
        (await cosmos.Operations.TryAppendAsync(map.TenantId, second, secondState, Cancel))
            .ShouldBe(AppendResult.Conflict);

        ToText(await StateAsync(map)).ShouldBe(before);
        (await cosmos.Operations.GetSinceAsync(map.TenantId, map.MapId, 0, 100, Cancel)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Map_larger_than_one_document_can_be_saved_and_read()
    {
        const int Rounds = 8;
        const int NodesPerRound = 100;
        var map = await CreateAsync(cosmos);
        var state = await StateAsync(map);
        for (var round = 0; round < Rounds; round++)
        {
            (var entry, state) = WithManyNodes(state, NodesPerRound, partsToUse: 4, firstPart: round * 4);
            (await cosmos.Operations.TryAppendAsync(map.TenantId, entry, state, Cancel)).ShouldBe(AppendResult.Saved);
        }

        var stored = await StateAsync(map);
        stored.Nodes.Count.ShouldBe((Rounds * NodesPerRound) + 1);
        ToText(stored).Length.ShouldBeGreaterThan(3_000_000);

        // A small change to a large map only writes the parts it touches.
        var changedId = stored.Nodes.Keys.First(id => id != Root);
        await map.AppliedAsync(Alice, new UpdateNodePayload(changedId, "Changed"));
        (await StateAsync(map)).Nodes[changedId].Label.ShouldBe("Changed");
    }

    [Fact]
    public async Task Operation_that_is_too_large_is_refused_and_changes_nothing()
    {
        var map = await CreateAsync(cosmos);
        var (entry, next) = WithManyNodes(await StateAsync(map), count: 300, partsToUse: SnapshotParts.Count, firstPart: 0);

        (await cosmos.Operations.TryAppendAsync(map.TenantId, entry, next, Cancel)).ShouldBe(AppendResult.TooLarge);

        (await StateAsync(map)).Version.ShouldBe(0);
        (await cosmos.Operations.GetSinceAsync(map.TenantId, map.MapId, 0, 10, Cancel)).ShouldBeEmpty();
        await map.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));
    }

    [Fact]
    public async Task Map_gets_a_copy_of_version_and_phase_for_lists()
    {
        var map = await CreateAsync(cosmos);
        await map.AppliedAsync(Alice, new SetPhasePayload(Phase.Ground));
        var operation = await map.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        var stored = (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();
        stored.Version.ShouldBe(2);
        stored.Phase.ShouldBe(Phase.Ground);
        stored.UpdatedAt.ShouldBe(operation.Timestamp);
    }

    [Fact]
    public async Task Late_copy_never_overwrites_a_newer_one()
    {
        var map = await CreateAsync(cosmos);
        await cosmos.Containers.Maps.PatchItemAsync<MapDocument>(
            map.MapId, CosmosContainers.TenantKey(map.TenantId), [PatchOperation.Set("/map/version", 50)],
            cancellationToken: Cancel);

        await map.AppliedAsync(Alice, new SetPhasePayload(Phase.Ground));

        var stored = (await cosmos.Maps.GetAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();
        stored.Version.ShouldBe(50);
        stored.Phase.ShouldBe(Phase.Seed);
    }

    private async Task<MapState> StateAsync(TestMap map) =>
        (await cosmos.Maps.GetStateAsync(map.TenantId, map.MapId, Cancel)).ShouldNotBeNull();

    private static (AppliedOperation Entry, MapState Next) Prepare(MapState state, OperationPayload payload)
    {
        var operation = new Operation(
            Guid.NewGuid().ToString(), state.TenantId, state.MapId, state.Version + 1, Alice, payload,
            SuggestionStatus.Accepted, null, null, DateTimeOffset.UnixEpoch);
        var applied = state.Apply(operation).ShouldBeOfType<OperationResult.Applied>();
        return (new AppliedOperation(operation, applied.Changes), applied.State);
    }

    /// <summary>
    /// Adds nodes with the longest possible text in one go, which no real operation can do, to a
    /// limited number of parts.
    /// </summary>
    private static (AppliedOperation Entry, MapState Next) WithManyNodes(
        MapState state, int count, int partsToUse, int firstPart)
    {
        var version = state.Version + 1;
        var body = new string('x', PayloadLimits.MaxTextLength);
        var nodes = Enumerable.Range(0, int.MaxValue)
            .Select(number => $"{version}-{number}")
            .Where(id => SnapshotParts.NumberOf(id) is var part && part >= firstPart && part < firstPart + partsToUse)
            .Take(count)
            .Select((id, order) => new Node(
                id, state.MapId, Root, id, body, NodeType.Idea, SuggestionStatus.Accepted, Alice, [], null, null,
                order, [], null));
        var next = state with
        {
            Version = version,
            Nodes = state.Nodes.AddRange(nodes.Select(node => KeyValuePair.Create(node.Id, node))),
        };

        var (entry, _) = Prepare(state, new AddNodePayload("unused", Root, "Unused"));
        return (entry with { Changes = ChangeSet.Between(state, next) }, next);
    }

    private static string ToText(MapState state) => JsonSerializer.Serialize(
        new
        {
            state.Version,
            state.Phase,
            state.RootNodeId,
            Nodes = state.Nodes.Values.OrderBy(node => node.Id, StringComparer.Ordinal),
            Edges = state.Edges.Values.OrderBy(edge => edge.Id, StringComparer.Ordinal),
            Changes = state.ProposedChanges.Values.OrderBy(change => change.Id, StringComparer.Ordinal),
            state.Outcome,
        },
        MapJson.CreateOptions());
}
