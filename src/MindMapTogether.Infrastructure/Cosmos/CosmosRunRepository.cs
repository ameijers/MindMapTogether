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
