using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Tests.Operations;

/// <summary>An engine with one empty map in each of two tenants. Both maps have the same id on purpose.</summary>
internal sealed class EngineFixture
{
    public const string Tenant = "tenant-1";
    public const string OtherTenant = "tenant-2";
    public const string MapId = "map";
    public const string Root = "root";

    public static readonly Actor Alice = new(ActorKind.Human, "alice", "Alice");
    public static readonly Actor Bob = new(ActorKind.Human, "bob", "Bob");
    public static readonly Actor Explorer = new(ActorKind.Agent, "explorer", "Explorer");

    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public EngineFixture()
    {
        foreach (var tenantId in new[] { Tenant, OtherTenant })
        {
            Store.Add(
                new Map(
                    MapId, tenantId, $"Map of {tenantId}", "Goal", OutcomeType.Plan, Phase.Seed, Alice.Id,
                    [new MapMember(Alice.Id, Alice.DisplayName, MapRole.Owner)],
                    new MapSettings(1m, 10m, false, AcceptancePolicy.ReviewAtCheckpoint, ["Explorer"]),
                    0, Now, Now),
                MapState.Create(tenantId, MapId, Root, $"Topic of {tenantId}", Alice, Now));
        }

        Engine = new OperationEngine(Authorization, Store, Store, Store, TimeProvider.System);
    }

    public InMemoryMapStore Store { get; } = new();

    public FakeMapAuthorization Authorization { get; } = new();

    public OperationEngine Engine { get; }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async Task<MapState> StateAsync(string tenantId = Tenant) =>
        (await Store.GetStateAsync(tenantId, MapId, Cancel)).ShouldNotBeNull();

    public Task<IReadOnlyList<AppliedOperation>> LogAsync(string tenantId = Tenant) =>
        Store.GetSinceAsync(tenantId, MapId, 0, int.MaxValue, Cancel);

    public Task<SubmitResult> SubmitAsync(OperationIntent intent) => Engine.SubmitAsync(intent, Cancel);

    public async Task<Operation> AppliedAsync(OperationIntent intent) =>
        (await SubmitAsync(intent)).ShouldBeOfType<SubmitResult.Applied>().Operation.Operation;

    public Task<Operation> AppliedAsync(Actor actor, OperationPayload payload, string? runId = null) =>
        AppliedAsync(Intent(actor, payload) with { RunId = runId });

    public async Task<RejectionReason> RejectedAsync(OperationIntent intent) =>
        (await SubmitAsync(intent)).ShouldBeOfType<SubmitResult.Rejected>().Rejection.Reason;

    public static OperationIntent Intent(Actor actor, OperationPayload payload, long baseVersion = 0) =>
        new(Tenant, MapId, actor, ClientOpId: null, baseVersion, payload);

    public AgentRun SaveRun(
        AcceptancePolicy policy = AcceptancePolicy.AutoAcceptLowRisk,
        RunStatus status = RunStatus.Running,
        string tenantId = Tenant)
    {
        var run = new AgentRun(
            "run-1", tenantId, MapId, RunMode.Autopilot, 3, 0, 1m, 0m, policy, null, status, Alice.Id, Now, null);
        Store.Save(run);
        return run;
    }
}
