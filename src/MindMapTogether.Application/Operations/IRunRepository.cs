using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Operations;

public interface IRunRepository
{
    Task<AgentRun?> GetAsync(string tenantId, string mapId, string runId, CancellationToken cancellationToken);
}
