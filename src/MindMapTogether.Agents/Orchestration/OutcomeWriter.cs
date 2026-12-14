using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Lets the Builder bring the outcome up to date without taking part in the chat. Normally with a
/// light model, because this happens often, and with its own model in the phase that it leads.
/// </summary>
internal sealed partial class OutcomeWriter(
    AgentRegistry registry,
    ModelConnector models,
    RunRecorder runs,
    IChatRepository messages,
    ToolServices services,
    ILogger<OutcomeWriter> logger)
{
    private readonly AgentRuntimeOptions _options = services.Options;

    /// <summary>Whether the map is in the phase in which the outcome is written.</summary>
    public async Task<bool> IsInLeadPhaseAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        await services.Maps.GetStateAsync(tenantId, mapId, cancellationToken) is { } state
        && registry.All.Any(agent => agent.KeepsOutcome && agent.LeadsPhase == state.Phase);

    /// <summary>Returns false when there was nothing to do, so that no model was used.</summary>
    public async Task<bool> WriteAsync(
        string tenantId, string mapId, string userId, CancellationToken cancellationToken)
    {
        if (await services.Maps.GetAsync(tenantId, mapId, cancellationToken) is not { } map
            || await services.Maps.GetStateAsync(tenantId, mapId, cancellationToken) is not { } state
            || registry.EnabledOn(map).FirstOrDefault(agent => agent.KeepsOutcome) is not { } builder
            || state.Nodes.Values.Count(node => node.IsActive()
                && node.Status == SuggestionStatus.Accepted && node.Id != state.RootNodeId) < _options.Outcome.MinNodes
            || await services.Costs.FindUsedUpAsync(map, userId, cancellationToken) is not null)
        {
            return false;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_options.MaxRoundTime);
        var run = await runs.StartAsync(map, userId, RunMode.Background, cancellationToken);
        using var round = new Round(run.Id, run.StartedBy, map);
        var status = RunStatus.Failed;
        try
        {
            await WriteAsync(round, state, builder, limit.Token);
            status = RunStatus.Completed;
        }
        catch (BudgetUsedUpException)
        {
            status = RunStatus.BudgetReached;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = RunStatus.Stopped;
            throw;
        }
        catch (Exception exception)
        {
            // Nobody is waiting for it, and the next change on the map is a new chance.
            LogFailed(exception, mapId);
        }
        finally
        {
            await runs.FinishAsync(run, status, round.Cost);
        }

        return true;
    }

    private async Task WriteAsync(
        Round round, MapState state, AgentDefinition builder, CancellationToken cancellationToken)
    {
        using var activity = AgentTelemetry.StartAgent(builder, round, state.Phase);
        var isLead = builder.LeadsPhase == state.Phase;
        var result = new TurnResult();
        using var client = new ChatClientBuilder(models.Connect(
                round, state.Phase, isLead ? builder.Deployment : _options.LightDeployment, builder.Id))
            .UseFunctionInvocation(configure: invoking =>
            {
                invoking.MaximumIterationsPerRequest = 2;
                invoking.FunctionInvoker = async (context, cancel) =>
                {
                    var answer = await context.Function.InvokeAsync(context.Arguments, cancel);

                    // Nobody reads what it has to say about it, so don't pay for that.
                    context.Terminate = result.HasUpdatedOutcome;
                    return answer;
                };
            })
            .Build();

        var history = await messages.GetLatestAsync(
            round.TenantId, round.MapId, before: null, _options.MaxHistoryMessages, cancellationToken);
        var documents = await services.Library.ListAsync(round.TenantId, round.MapId, cancellationToken);
        var outline = round.Untrusted.Wrap(MapOutline.OfMap(
            state, round.Aliases, _options.MaxMapTokens, acceptedOnly: true, withBodies: true));
        await client.GetResponseAsync(
            [
                new ChatMessage(
                    ChatRole.User,
                    $"""
                    {Situation.Describe(round, state, history, documents, services)}

                    The map as it is now:
                    {outline}

                    {TurnAgent.DescribeOutcome(round, state, services.TimeProvider)}
                    The current phase is {state.Phase}.

                    The map has changed. You are working in the background, so nobody reads what you write as an answer. Bring the outcome up to date with one call of update_outcome. Change only what the map or the conversation gives you a reason for. When nothing has to change, answer "Nothing" and use no tool.
                    """),
            ],
            new ChatOptions
            {
                Instructions = builder.Instructions,
                MaxOutputTokens = isLead ? builder.MaxOutputTokens : _options.Outcome.MaxOutputTokens,
                Reasoning = new ReasoningOptions { Effort = isLead ? builder.ReasoningEffort : ReasoningEffort.Low },
                Tools = new AgentToolbox(services, round, builder, result)
                    .Create(tool => tool == AgentToolbox.UpdateOutcome),
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The outcome of map {MapId} could not be updated.")]
    private partial void LogFailed(Exception exception, string mapId);
}
