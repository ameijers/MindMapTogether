using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// "Let the team work" (README section 7): one round at a time, so that people can get an answer in
/// between. Afterwards there is one message in the chat, with what the team has brought.
/// </summary>
internal sealed partial class AutopilotRunner(
    AgentRegistry registry,
    ModelConnector models,
    RunRecorder runs,
    RoundPlanner planner,
    GroupChat group,
    CheckpointWriter checkpoints,
    OutcomeKeeper outcomes,
    IChatRepository messages,
    ToolServices services,
    ILogger<AutopilotRunner> logger)
{
    private readonly AgentRuntimeOptions _options = services.Options;

    /// <summary>Does one round. Returns false when the run has ended.</summary>
    public async Task<bool> WorkAsync(TeamRun team, CancellationToken stoppingToken)
    {
        End? end;
        try
        {
            using var limit = new CancellationTokenSource(_options.MaxRoundTime, services.TimeProvider);
            using var any = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, limit.Token, team.Stopped);
            end = await RunRoundAsync(team, any.Token);
        }
        catch (Exception exception) when (stoppingToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The app is stopping.", exception, stoppingToken);
        }
        catch (Exception) when (team.Stopped.IsCancellationRequested)
        {
            end = new End(RunEndReason.StoppedByPerson);
        }
        catch (BudgetUsedUpException exception)
        {
            end = new End(RunEndReason.BudgetReached, Budget: exception.Kind);
        }
        catch (Exception exception)
        {
            // Including a round that took too long.
            LogFailed(exception, team.Run.MapId);
            end = new End(RunEndReason.Failed);
        }

        if (end is null)
        {
            return true;
        }

        await EndAsync(team, end, stoppingToken);
        return false;
    }

    /// <summary>For a run that cannot go on, because the app stops or has stopped in the meantime.</summary>
    public Task InterruptAsync(TeamRun team) =>
        EndAsync(team, new End(RunEndReason.Interrupted), CancellationToken.None);

    /// <param name="Explanation">What the Facilitator says about it.</param>
    private sealed record End(RunEndReason Reason, string? Explanation = null, BudgetKind? Budget = null);

    /// <summary>Returns null when there is more to do.</summary>
    private async Task<End?> RunRoundAsync(TeamRun team, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = team.Run;
        if (await services.Maps.GetAsync(run.TenantId, run.MapId, cancellationToken) is not { } map
            || await services.Maps.GetStateAsync(run.TenantId, run.MapId, cancellationToken) is not { } state)
        {
            return new End(RunEndReason.Failed);
        }

        if (run.FocusNodeId is { } focusId && state.FindActiveNode(focusId) is null)
        {
            return new End(RunEndReason.NothingNew, "The branch that the team worked on is no longer on the map.");
        }

        var documents = await services.Library.ListAsync(map.TenantId, map.Id, cancellationToken);
        var agents = AgentsFor(map, state, hasSources: documents.Count > 0 || services.CanSearchWeb(map));
        if (agents.Count == 0)
        {
            return new End(RunEndReason.Enough, "There are no agents on this map that can do something now.");
        }

        var number = run.RoundsCompleted + 1;
        var plan = string.Empty;
        var work = new TeamWork(run, _options.For(map.Settings.Reach).SuggestionsPerRun);
        using var round = new Round(run.Id, run.StartedBy, map, work);
        work.Reported = ShowTurnAsync;
        using var activity = AgentTelemetry.Start("agent_team_round", round, state.Phase);
        try
        {
            await services.Notifier.TeamStatusChangedAsync(
                new TeamStatus(round.TenantId, round.MapId, TeamActivity.Choosing));
            var history = await messages.GetLatestAsync(
                map.TenantId, map.Id, before: null, _options.MaxHistoryMessages, cancellationToken);
            var conversation =
                $"{Situation.Describe(round, state, history, documents, services)}\n\n{RunReport.Write(round, run, registry)}";
            var (reason, turns) = await PlanAsync(round, state, agents, conversation, number, cancellationToken);
            plan = reason;
            if (turns.Count == 0)
            {
                return new End(RunEndReason.Enough, reason);
            }

            await group.SpeakAsync(round, state, turns, conversation, cancellationToken);
        }
        finally
        {
            // Also when it breaks off: what is on the map and what it cost belongs to this run.
            Update(isComplete: !cancellationToken.IsCancellationRequested && round is { UsedUp: null, HasFailed: false });
        }

        await runs.SaveAsync(team.Run);
        return round.UsedUp is { } kind ? new End(RunEndReason.BudgetReached, Budget: kind)
            : work.Turns.Count == work.Failures ? new End(RunEndReason.Failed)
            : !work.HasBroughtSomething ? new End(RunEndReason.NothingNew)
            : work.IsFull ? new End(RunEndReason.ManySuggestions)
            : team.Run.RoundsCompleted >= run.RoundsRequested ? new End(RunEndReason.RoundsDone)
            : round.IsRunBudgetUsedUp ? new End(RunEndReason.BudgetReached, Budget: BudgetKind.Run)
            : null;

        void Update(bool isComplete) => team.Run = run with
        {
            RoundsCompleted = isComplete && work.Turns.Count > 0 ? number : run.RoundsCompleted,
            CostSoFar = run.CostSoFar + round.Cost,
            Counts = work.Counts,
            Rounds = work.Turns.Count == 0
                ? run.Rounds
                : [.. run.Rounds ?? [], new RunRound(number, UntrustedText.Cut(plan, MaxPlanLength), [.. work.Turns])],
        };

        Task ShowTurnAsync()
        {
            Update(isComplete: false);
            return runs.ShowAsync(team.Run);
        }
    }

    private const int MaxPlanLength = 400;

    /// <summary>
    /// The Facilitator plans and does not take a turn. Who has nothing to work with stays out of it,
    /// and the agent that leads this phase comes first.
    /// </summary>
    private List<AgentDefinition> AgentsFor(Map map, MapState state, bool hasSources) =>
        [.. registry.EnabledOn(map)
            .Where(agent => agent.Id != AgentRegistry.FacilitatorId && (hasSources || !agent.NeedsSources))
            .OrderByDescending(agent => agent.LeadsPhase == state.Phase)];

    private async Task<(string Reason, IReadOnlyList<SpeakerTurn> Turns)> PlanAsync(
        Round round, MapState state, IReadOnlyList<AgentDefinition> agents, string conversation, int number,
        CancellationToken cancellationToken)
    {
        var run = round.Work!;
        using var client = models.Connect(
            round, state.Phase, _options.LightDeployment, AgentRegistry.FacilitatorId);
        var outline = round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, _options.MaxMapTokens, withNoteStarts: true));
        var branch = run.FocusNodeId is { } id && state.FindActiveNode(id) is { } focus
            ? $"\nThe team may only work on this node and what is below it:\n{round.Untrusted.Wrap(MapOutline.Line(focus, round.Aliases, withBody: true))}"
            : null;
        var lead = agents.FirstOrDefault(agent => agent.LeadsPhase == state.Phase);
        var plan = await planner.PlanAsync(
            client,
            $"""
            {conversation}

            The map as it is now:
            {outline}{branch}

            The current phase is {state.Phase}.{(lead is null ? null : $" The {lead.Name} has the lead in it.")}
            You plan round {number} of at most {round.Work!.RoundsRequested}. The team can still make {Math.Max(_options.For(round.Map.Settings.Reach).SuggestionsPerRun - run.Counts.Total, 0)} suggestions in this run.
            """,
            agents, cancellationToken);
        return (plan.Reason, [.. plan.Turns.Select(turn => new SpeakerTurn(
            turn.Agent, turn.Task, TurnReason.TeamWork, [], group.BranchesFor(round, state, turn.Agent, turn.Branches)))]);
    }

    /// <summary>Not cancelled with the run: people must hear how it ended.</summary>
    private async Task EndAsync(TeamRun team, End end, CancellationToken stoppingToken)
    {
        var run = team.Run;
        CheckpointText? written = null;
        Map? map = null;
        if (end.Reason is not (RunEndReason.Interrupted or RunEndReason.StoppedByPerson)
            && await services.Maps.GetAsync(run.TenantId, run.MapId, stoppingToken) is { } found)
        {
            map = found;
            if (run.Counts is { Total: > 0 } && end.Reason is not (RunEndReason.BudgetReached or RunEndReason.Failed)
                && await services.Maps.GetStateAsync(run.TenantId, run.MapId, stoppingToken) is { } state)
            {
                using var round = new Round(
                    run.Id, run.StartedBy, found, new TeamWork(run, _options.For(found.Settings.Reach).SuggestionsPerRun));
                written = await checkpoints.WriteAsync(round, state, run, registry, stoppingToken);
                run = run with { CostSoFar = run.CostSoFar + round.Cost };
                if (written is { IsPhaseFinished: true } && run.FocusNodeId is null)
                {
                    await SuggestNextPhaseAsync(run, found, state);
                }
            }
        }

        // First the run and then the message, so that its buttons work as soon as it is there.
        run = run with
        {
            Status = end.Reason switch
            {
                RunEndReason.BudgetReached => RunStatus.BudgetReached,
                RunEndReason.StoppedByPerson or RunEndReason.Interrupted => RunStatus.Stopped,
                RunEndReason.Failed => RunStatus.Failed,
                _ => RunStatus.Completed,
            },
            EndReason = end.Reason,
            EndedAt = services.TimeProvider.GetUtcNow(),
        };
        team.Run = run;
        await runs.SaveAsync(run);
        AppMetrics.RunEnded(run.Mode.ToString(), run.Status.ToString());
        await PostAsync(run, written?.Text.Trim() ?? Describe(team, end, map));
        await services.Notifier.TeamStatusChangedAsync(new TeamStatus(run.TenantId, run.MapId, TeamActivity.Idle));
        if (run.Counts is { Accepted: > 0 })
        {
            outcomes.MapChanged(new MapKey(run.TenantId, run.MapId), run.StartedBy);
        }
    }

    /// <summary>By the Facilitator, or by the app when the Facilitator is switched off.</summary>
    private async Task PostAsync(AgentRun run, string text)
    {
        var checkpoint = new Checkpoint(
            run.Status, run.EndReason ?? RunEndReason.Failed, run.RoundsCompleted, run.Counts ?? RunCounts.None,
            run.CostSoFar, services.Costs.Currency);
        var now = services.TimeProvider.GetUtcNow();
        var facilitator = registry.All.First(agent => agent.Id == AgentRegistry.FacilitatorId);
        var posted = await services.Chat.PostAsAgentAsync(
            run.TenantId, run.MapId, facilitator.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.Checkpoint, text, run.Id, now, Checkpoint: checkpoint),
            CancellationToken.None);
        if (posted.Status == Application.ServiceStatus.NotFound)
        {
            // The map was deleted in the meantime.
            return;
        }

        await services.Notifier.MessagePostedAsync(posted.Value?.Message
            ?? await services.Chat.PostCheckpointAsync(
                run.TenantId, run.MapId, text, run.Id, checkpoint, CancellationToken.None));
    }

    /// <summary>People confirm it, as always. Not when somebody has already suggested another phase.</summary>
    private async Task SuggestNextPhaseAsync(AgentRun run, Map map, MapState state)
    {
        if (state.Phase == Phase.Shape
            || registry.EnabledOn(map).FirstOrDefault(agent => agent.Id == AgentRegistry.FacilitatorId) is not { } facilitator
            || state.ProposedChanges.Values.Any(change =>
                change is { Status: SuggestionStatus.Proposed, Payload: SetPhasePayload }))
        {
            return;
        }

        var result = await services.Engine.SubmitAsync(
            new OperationIntent(
                run.TenantId, run.MapId, facilitator.Actor, ClientOpId: null, state.Version,
                new SetPhasePayload(state.Phase + 1), run.Id),
            CancellationToken.None);
        if (result is SubmitResult.Applied applied)
        {
            await services.Notifier.OperationAppliedAsync(applied.Operation);
        }
    }

    /// <summary>For when there is no model to write something, or nothing to write about.</summary>
    private string Describe(TeamRun team, End end, Map? map)
    {
        var what = end switch
        {
            { Budget: { } kind } when map is not null => BudgetText.ForAgents(kind, map, services.Costs.Currency),
            { Explanation: { Length: > 0 } explanation } => explanation,
            { Reason: RunEndReason.BudgetReached } => "The team has stopped, because the budget is used up.",
            { Reason: RunEndReason.StoppedByPerson } => $"{team.StoppedBy} stopped the team.",
            { Reason: RunEndReason.Interrupted } => "The app was restarted, so the team could not go on.",
            { Reason: RunEndReason.Failed } => "Something went wrong, so the team could not go on.",
            { Reason: RunEndReason.NothingNew } => "The team found nothing new to suggest.",
            { Reason: RunEndReason.ManySuggestions } => "There is enough to look at now, so the team has stopped.",
            _ => "The team is ready.",
        };
        return team.Run.Counts is { Total: > 0 } ? $"{what} What was done until then is on the map." : what;
    }

    [LoggerMessage(LogLevel.Error, "A round of the team on map {MapId} failed.")]
    private partial void LogFailed(Exception exception, string mapId);
}
