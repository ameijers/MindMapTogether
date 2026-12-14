using Microsoft.Azure.Cosmos;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosRunRepository(CosmosContainers containers) : IRunRepository
{
    public async Task<AgentRun?> GetAsync(
        string tenantId, string mapId, string runId, CancellationToken cancellationToken)
    {
        if (!CosmosContainers.IsValidId(runId))
        {
            return null;
        }

        var response = await containers.Runs.FindAsync<RunDocument>(
            runId, CosmosContainers.MapKey(tenantId, mapId), cancellationToken);
        return response?.Resource.Run;
    }

    /// <summary>The id of a run contains the time at which it started.</summary>
    public async Task<IReadOnlyList<AgentRun>> ListLatestAsync(
        string tenantId, string mapId, RunMode mode, int maxCount, CancellationToken cancellationToken) =>
        await containers.Runs.QueryAsync<AgentRun>(
            CosmosContainers.MapKey(tenantId, mapId),
            new QueryDefinition(
                "SELECT VALUE c.run FROM c WHERE c.run.mode = @mode ORDER BY c.id DESC OFFSET 0 LIMIT @maxCount")
                .WithParameter("@mode", mode.ToString())
                .WithParameter("@maxCount", maxCount),
            cancellationToken);

    public async Task SaveAsync(string tenantId, AgentRun run, CancellationToken cancellationToken)
    {
        if (run.TenantId != tenantId)
        {
            throw new ArgumentException("The run must belong to this tenant.", nameof(run));
        }

        await containers.Runs.UpsertItemAsync(
            new RunDocument(run.Id, tenantId, run.MapId, run), CosmosContainers.MapKey(tenantId, run.MapId),
            cancellationToken: cancellationToken);
    }
}
