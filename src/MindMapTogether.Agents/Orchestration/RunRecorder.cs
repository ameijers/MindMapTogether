using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Stores what the agents do as runs, to which their suggestions, messages and tokens belong.</summary>
internal sealed class RunRecorder(
    IRunRepository runs, ICostService costs, IMapNotifier notifier, TimeProvider timeProvider)
{
    /// <summary>For a reaction of one round. Only the budgets of the map and the person count for it.</summary>
    public async Task<AgentRun> StartAsync(
        Map map, string userId, RunMode mode, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var run = new AgentRun(
            Guid.CreateVersion7(now).ToString(), map.TenantId, map.Id, mode, RoundsRequested: 1, RoundsCompleted: 0,
            map.Settings.RunBudget, CostSoFar: 0, AcceptancePolicy.ReviewAtCheckpoint, FocusNodeId: null,
            RunStatus.Running, userId, now, EndedAt: null);
        await runs.SaveAsync(map.TenantId, run, cancellationToken);
        AppMetrics.RunStarted(mode.ToString());
        return run;
    }

    /// <summary>Not cancelled with the run: it has to be closed in any case.</summary>
    public async Task FinishAsync(AgentRun run, RunStatus status, decimal cost)
    {
        await runs.SaveAsync(
            run.TenantId,
            run with
            {
                Status = status,
                RoundsCompleted = status == RunStatus.Completed ? 1 : 0,
                CostSoFar = cost,
                EndedAt = timeProvider.GetUtcNow(),
            },
            CancellationToken.None);
        AppMetrics.RunEnded(run.Mode.ToString(), status.ToString());
        await ShowCostAsync(run);
    }

    /// <summary>Stores a run of the team, and shows everybody how far it is.</summary>
    public async Task SaveAsync(AgentRun run)
    {
        await runs.SaveAsync(run.TenantId, run, CancellationToken.None);
        await ShowAsync(run);
    }

    public async Task ShowAsync(AgentRun run)
    {
        await notifier.RunChangedAsync(run);
        await ShowCostAsync(run);
    }

    private async Task ShowCostAsync(AgentRun run) => await notifier.UsageChangedAsync(new UsageChange(
        run.TenantId, run.MapId, await costs.GetMapCostAsync(run.TenantId, run.MapId, CancellationToken.None),
        costs.Currency));
}
