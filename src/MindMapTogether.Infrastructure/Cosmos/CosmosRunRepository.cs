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
}
