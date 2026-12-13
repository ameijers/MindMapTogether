using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

/// <summary>
/// A map under test. Starts with only the root node "root". Every applied operation is checked
/// against the map invariants.
/// </summary>
internal sealed class Scenario
{
    public const string Root = "root";
    public const string Run = "run-1";

    public static readonly Actor Alice = new(ActorKind.Human, "alice", "Alice");
    public static readonly Actor Bob = new(ActorKind.Human, "bob", "Bob");
    public static readonly Actor Explorer = new(ActorKind.Agent, "explorer", "Explorer");
    public static readonly Actor App = new(ActorKind.System, "app", "MindMapTogether");

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public MapState State { get; private set; } = MapState.Create("tenant", "map", Root, "Topic", Alice, Start);

    public List<AppliedOperation> Log { get; } = [];

    /// <summary>Adds accepted nodes; "a" goes under the root and "a>b" puts b under a.</summary>
    public Scenario WithNodes(params string[] paths)
    {
        foreach (var path in paths)
        {
            var parts = path.Split('>');
            Do(new AddNodePayload(parts[^1], parts.Length > 1 ? parts[^2] : Root, parts[^1]));
        }

        return this;
    }

    /// <summary>Alice does something that must succeed.</summary>
    public AppliedOperation Do(OperationPayload payload) => DoAs(Alice, payload);

    public AppliedOperation DoAs(Actor actor, OperationPayload payload) =>
        Apply(actor, payload, SuggestionStatus.Accepted, runId: null);

    /// <summary>The Explorer proposes something that must be valid. Returns the id of the operation.</summary>
    public string Propose(OperationPayload payload, string? runId = Run) =>
        Apply(Explorer, payload, SuggestionStatus.Proposed, runId).Operation.Id;

    public AppliedOperation Apply(Actor actor, OperationPayload payload, SuggestionStatus status, string? runId)
    {
        var operation = NewOperation(actor, payload, status, runId);
        var applied = State.Apply(operation).ShouldBeOfType<OperationResult.Applied>(
            $"{payload} should have been applied.");

        MapInvariants.FindViolations(applied.State).ShouldBeEmpty();
        applied.State.Version.ShouldBe(operation.Seq);

        State = applied.State;
        Log.Add(new AppliedOperation(operation, applied.Changes));
        return Log[^1];
    }

    /// <summary>Tries something as Alice that must be refused, and returns why.</summary>
    public RejectionReason Refused(OperationPayload payload) => RefusedAs(Alice, payload);

    public RejectionReason RefusedAs(
        Actor actor,
        OperationPayload payload,
        SuggestionStatus status = SuggestionStatus.Accepted,
        string? runId = null) =>
        State.Apply(NewOperation(actor, payload, status, runId))
            .ShouldBeOfType<OperationResult.Rejected>($"{payload} should have been refused.")
            .Rejection.Reason;

    public static UndoPayload UndoOf(AppliedOperation applied) => new(applied.Operation.Id, applied.Changes);

    public Node Node(string id) => State.Nodes[id];

    public Edge Edge(string id) => State.Edges[id];

    public IEnumerable<string> ChildrenOf(string id) => State.ChildrenOf(id).Select(node => node.Id);

    public Operation NewOperation(Actor actor, OperationPayload payload, SuggestionStatus status, string? runId)
    {
        var seq = State.Version + 1;
        return new Operation(
            $"op-{seq}", State.TenantId, State.MapId, seq, actor, payload, status, runId,
            ClientOpId: null, Start.AddMinutes(seq));
    }
}
