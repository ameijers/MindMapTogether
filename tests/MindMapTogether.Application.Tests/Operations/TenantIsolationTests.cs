using MindMapTogether.Domain.Operations;
using static MindMapTogether.Application.Tests.Operations.EngineFixture;

namespace MindMapTogether.Application.Tests.Operations;

/// <summary>Two tenants have a map with the same id. Neither may notice the other.</summary>
public sealed class TenantIsolationTests
{
    private readonly EngineFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Change_reaches_only_the_map_of_the_own_tenant()
    {
        await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        var other = await _fixture.StateAsync(OtherTenant);
        other.Version.ShouldBe(0);
        other.Nodes.Keys.ShouldBe([Root]);
        (await _fixture.LogAsync(OtherTenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Maps_are_read_per_tenant()
    {
        (await _fixture.Store.GetAsync(Tenant, MapId, Cancel)).ShouldNotBeNull().TenantId.ShouldBe(Tenant);
        (await _fixture.Store.GetAsync(OtherTenant, MapId, Cancel)).ShouldNotBeNull().TenantId.ShouldBe(OtherTenant);
        (await _fixture.Store.GetAsync("tenant-3", MapId, Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Map_of_another_tenant_looks_like_it_does_not_exist()
    {
        (await _fixture.RejectedAsync(
                Intent(Alice, new AddNodePayload("a", Root, "A")) with { TenantId = "tenant-3" }))
            .ShouldBe(RejectionReason.MapNotFound);
    }

    [Fact]
    public async Task Operation_of_another_tenant_cannot_be_undone()
    {
        var operation = await _fixture.AppliedAsync(Alice, new AddNodePayload("a", Root, "A"));

        (await _fixture.RejectedAsync(Intent(Alice, new UndoPayload(operation.Id)) with { TenantId = OtherTenant }))
            .ShouldBe(RejectionReason.OperationNotFound);
    }

    [Fact]
    public async Task Client_operation_id_of_another_tenant_is_not_recognised()
    {
        var intent = Intent(Alice, new AddNodePayload("a", Root, "A")) with { ClientOpId = "c1" };
        var first = await _fixture.AppliedAsync(intent);

        var other = await _fixture.AppliedAsync(intent with { TenantId = OtherTenant });

        other.Id.ShouldNotBe(first.Id);
        other.TenantId.ShouldBe(OtherTenant);
    }

    [Fact]
    public async Task Run_of_another_tenant_cannot_be_used()
    {
        var run = _fixture.SaveRun(tenantId: OtherTenant);

        (await _fixture.RejectedAsync(Intent(Explorer, new AddNodePayload("a", Root, "A")) with { RunId = run.Id }))
            .ShouldBe(RejectionReason.RunNotActive);
    }
}
