using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Application;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>What somebody asks of the team.</summary>
/// <param name="Budget">At most the budget for a run that the owner of the map has set.</param>
/// <param name="FocusNodeId">The branch to work on; null for the whole map.</param>
/// <param name="Goal">What to focus on, in the words of the person; null when there is nothing special.</param>
public sealed record NewRun(
    int Rounds, decimal Budget, AcceptancePolicy Policy = AcceptancePolicy.ReviewAtCheckpoint,
    string? FocusNodeId = null, string? Goal = null);

/// <summary>Starts and stops "Let the team work" for people, and shows what was done.</summary>
public sealed partial class AutopilotService(
    IMapAuthorization authorization,
    IMapRepository maps,
    IRunRepository runs,
    IChatModelFactory models,
    ICostService costs,
    ChatService chat,
    IMapNotifier notifier,
    AgentRegistry registry,
    AgentDispatcher dispatcher,
    AgentRuntimeOptions options,
    TimeProvider timeProvider,
    ILogger<AutopilotService> logger)
{
    public const int MaxGoalLength = 500;
    public const int MaxListed = 20;

    /// <summary>Those who may change the map: it costs money, and it puts suggestions on it.</summary>
    public async Task<ServiceResult<AgentRun>> StartAsync(
        ICurrentUser user, string mapId, NewRun request, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<AgentRun>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (await maps.GetAsync(user.TenantId, mapId, cancellationToken) is not { } map
            || await maps.GetStateAsync(user.TenantId, mapId, cancellationToken) is not { } state)
        {
            return ServiceResult.NotFound<AgentRun>();
        }

        if (await FindProblemAsync(user, map, state, request, cancellationToken) is { } problem)
        {
            return ServiceResult.Invalid<AgentRun>(problem);
        }

        var now = timeProvider.GetUtcNow();
        var goal = request.Goal?.Trim();
        var run = new AgentRun(
            Guid.CreateVersion7(now).ToString(), map.TenantId, map.Id, RunMode.Autopilot, request.Rounds,
            RoundsCompleted: 0, request.Budget, CostSoFar: 0, request.Policy,
            request.FocusNodeId == state.RootNodeId ? null : request.FocusNodeId, RunStatus.Running, user.UserId, now,
            EndedAt: null, string.IsNullOrEmpty(goal) ? null : goal, EndReason: null, Rounds: [], RunCounts.None);

        // Stored before the team starts: the operation engine looks it up for every suggestion.
        await runs.SaveAsync(map.TenantId, run, CancellationToken.None);
        if (!dispatcher.TryStartTeam(run))
        {
            // Two people at the same moment.
            await runs.SaveAsync(
                map.TenantId, run with { Status = RunStatus.Stopped, EndReason = RunEndReason.Interrupted, EndedAt = now },
                CancellationToken.None);
            return ServiceResult.Invalid<AgentRun>(AlreadyWorking);
        }

        AppMetrics.RunStarted(nameof(RunMode.Autopilot));
        await notifier.RunChangedAsync(run);
        await notifier.MessagePostedAsync(await chat.PostNoticeAsync(
            map.TenantId, map.Id, Announce(user.DisplayName, run, state), run.Id, CancellationToken.None));
        return ServiceResult.Ok(run);
    }

    /// <summary>Everybody who may start a run can also stop one, whoever started it.</summary>
    public async Task<ServiceResult<AgentRun>> StopAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken) =>
        await RefuseAsync<AgentRun>(user, mapId, MapAccess.Edit, cancellationToken)
            ?? (dispatcher.StopTeam(user.TenantId, mapId, user.DisplayName) is { } run
                ? ServiceResult.Ok(run)
                : ServiceResult.Invalid<AgentRun>("The team is not working on this map."));

    /// <summary>The latest runs, the newest first.</summary>
    public async Task<ServiceResult<IReadOnlyList<AgentRun>>> ListAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<IReadOnlyList<AgentRun>>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return ServiceResult.Ok<IReadOnlyList<AgentRun>>(
            [.. await ListAsync(user.TenantId, mapId, MaxListed, cancellationToken)]);
    }

    /// <summary>The run that is going on now, for somebody who has just opened the map.</summary>
    public async Task<AgentRun?> FindCurrentAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        if (dispatcher.FindTeam(tenantId, mapId) is { } current)
        {
            return current;
        }

        await ListAsync(tenantId, mapId, maxCount: 1, cancellationToken);
        return null;
    }

    public async Task<ServiceResult<RunEstimate>> EstimateAsync(
        ICurrentUser user, string mapId, int rounds, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<RunEstimate>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (rounds < 1 || rounds > options.MaxRunRounds)
        {
            return ServiceResult.Invalid<RunEstimate>(WrongRounds);
        }

        return await maps.GetAsync(user.TenantId, mapId, cancellationToken) is { } map
            && await maps.GetStateAsync(user.TenantId, mapId, cancellationToken) is { } state
                ? ServiceResult.Ok(RunEstimate.Make(
                    map, state, rounds, registry.EnabledOn(map), options, models.IsAvailable && options.AllowWebSearch,
                    costs))
                : ServiceResult.NotFound<RunEstimate>();
    }

    private const string AlreadyWorking = "The team is already working on this map.";

    private string WrongRounds => $"Choose 1 to {options.MaxRunRounds} rounds.";

    private async Task<string?> FindProblemAsync(
        ICurrentUser user, Map map, MapState state, NewRun request, CancellationToken cancellationToken)
    {
        if (!models.IsAvailable)
        {
            return "There are no agents, because no models are connected.";
        }

        if (request.Rounds < 1 || request.Rounds > options.MaxRunRounds)
        {
            return WrongRounds;
        }

        if (request.Budget <= 0 || request.Budget > map.Settings.RunBudget)
        {
            return $"The budget must be more than 0 and at most {BudgetText.Amount(map.Settings.RunBudget, costs.Currency)}. The owner of the map can raise that limit.";
        }

        if (!Enum.IsDefined(request.Policy))
        {
            return "This acceptance policy does not exist.";
        }

        if (request.Goal?.Trim().Length > MaxGoalLength)
        {
            return $"The question for the team can have at most {MaxGoalLength} characters.";
        }

        if (request.FocusNodeId is { } focusId
            && state.FindActiveNode(focusId) is not { Status: SuggestionStatus.Accepted })
        {
            return "The team can only work on a branch that is on the map and accepted.";
        }

        if (registry.EnabledOn(map).All(agent => agent.Id == AgentRegistry.FacilitatorId))
        {
            return "There is no agent on this map that can work for you.";
        }

        if (dispatcher.FindTeam(map.TenantId, map.Id) is not null)
        {
            return AlreadyWorking;
        }

        return await costs.FindUsedUpAsync(map, user.UserId, cancellationToken) is { } kind
            ? BudgetText.ForAgents(kind, map, costs.Currency)
            : null;
    }

    private string Announce(string name, AgentRun run, MapState state)
    {
        var rounds = run.RoundsRequested == 1 ? "1 round" : $"at most {run.RoundsRequested} rounds";
        var branch = run.FocusNodeId is { } id && state.FindActiveNode(id) is { } node
            ? $" on “{UntrustedText.OneLine(node.Label)}”"
            : null;
        var goal = run.Goal is { } text ? $" Focus: {UntrustedText.OneLine(text)}" : null;
        return $"{name} let the team work{branch}: {rounds}, for at most {BudgetText.Amount(run.Budget, costs.Currency)}.{goal}";
    }

    /// <summary>
    /// A run is kept in memory while it is going on. So when the store says that one is running and it is
    /// not there, the app has stopped in the middle of it.
    /// </summary>
    private async Task<List<AgentRun>> ListAsync(
        string tenantId, string mapId, int maxCount, CancellationToken cancellationToken)
    {
        var found = (await runs.ListLatestAsync(
            tenantId, mapId, RunMode.Autopilot, maxCount, cancellationToken)).ToList();
        var current = dispatcher.FindTeam(tenantId, mapId);
        for (var i = 0; i < found.Count; i++)
        {
            if (found[i].Id == current?.Id)
            {
                found[i] = current;
            }
            else if (found[i].Status == RunStatus.Running)
            {
                LogInterrupted(found[i].Id, mapId);
                found[i] = await dispatcher.CloseTeamAsync(found[i]);
            }
        }

        return found;
    }

    private async Task<ServiceResult<T>?> RefuseAsync<T>(
        ICurrentUser user, string mapId, MapAccess access, CancellationToken cancellationToken)
        where T : class =>
        ServiceResult.Refuse<T>(
            await authorization.CheckAsync(user.TenantId, mapId, user.Actor, access, cancellationToken));

    [LoggerMessage(LogLevel.Warning, "Run {RunId} on map {MapId} was interrupted by a restart of the app.")]
    private partial void LogInterrupted(string runId, string mapId);
}
