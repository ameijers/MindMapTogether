using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Operations;

public interface IRunRepository
{
    Task<AgentRun?> GetAsync(string tenantId, string mapId, string runId, CancellationToken cancellationToken);

    /// <summary>The latest runs of one kind, the newest first.</summary>
    Task<IReadOnlyList<AgentRun>> ListLatestAsync(
        string tenantId, string mapId, RunMode mode, int maxCount, CancellationToken cancellationToken);

    /// <summary>Saves a new run, or replaces what was stored. Only the agent runtime writes runs.</summary>
    Task SaveAsync(string tenantId, AgentRun run, CancellationToken cancellationToken);
}
