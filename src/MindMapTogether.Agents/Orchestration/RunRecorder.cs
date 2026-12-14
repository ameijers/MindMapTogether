using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Stores what the agents do as runs, to which their suggestions, messages and tokens belong.</summary>
internal sealed class RunRecorder(IRunRepository runs, TimeProvider timeProvider)
{
    public async Task<AgentRun> StartAsync(
        Map map, string userId, RunMode mode, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var run = new AgentRun(
            Guid.CreateVersion7(now).ToString(), map.TenantId, map.Id, mode, RoundsRequested: 1, RoundsCompleted: 0,
            map.Settings.RunBudget, CostSoFar: 0, AcceptancePolicy.ReviewAtCheckpoint, FocusNodeId: null,
            RunStatus.Running, userId, now, EndedAt: null);
        await runs.SaveAsync(map.TenantId, run, cancellationToken);
        return run;
    }

    /// <summary>Not cancelled with the run: it has to be closed in any case.</summary>
    public Task FinishAsync(AgentRun run, RunStatus status) => runs.SaveAsync(
        run.TenantId,
        run with
        {
            Status = status,
            RoundsCompleted = status == RunStatus.Completed ? 1 : 0,
            EndedAt = timeProvider.GetUtcNow(),
        },
        CancellationToken.None);
}
