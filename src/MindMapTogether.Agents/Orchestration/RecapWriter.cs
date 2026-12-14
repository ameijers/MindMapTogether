using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using AiMessage = Microsoft.Extensions.AI.ChatMessage;
using ChatMessage = MindMapTogether.Domain.Chat.ChatMessage;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// The recaps of the Facilitator (README section 6.1): every now and then, and for somebody who comes
/// back after others have talked. A recap is extra, so when it fails nobody hears about it.
/// </summary>
internal sealed partial class RecapWriter(
    AgentRegistry registry,
    ModelConnector models,
    RunRecorder runs,
    IChatRepository messages,
    ToolServices services,
    ILogger<RecapWriter> logger)
{
    private static readonly string Instructions = PromptFiles.Read("recap.md");

    private readonly AgentRuntimeOptions _options = services.Options;

    public async Task WriteWhenDueAsync(
        Map map, IReadOnlyList<AgentTrigger> triggers, CancellationToken cancellationToken)
    {
        if (registry.EnabledOn(map).FirstOrDefault(agent => agent.Id == AgentRegistry.FacilitatorId) is not { } facilitator)
        {
            return;
        }

        // Enough to count, and to read what people have missed.
        var history = await messages.GetLatestAsync(
            map.TenantId, map.Id, before: null, _options.MaxHistoryMessages + _options.RecapAfterMessages,
            cancellationToken);
        if (FindReason(map, history, triggers) is not { } userId
            || await services.Costs.FindUsedUpAsync(map, userId, cancellationToken) is not null)
        {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_options.MaxRoundTime);
        var run = await runs.StartAsync(map, userId, RunMode.Interactive, cancellationToken);
        using var round = new Round(run.Id, run.StartedBy, map);
        var status = RunStatus.Failed;
        try
        {
            await WriteAsync(round, facilitator, history, limit.Token);
            status = RunStatus.Completed;
        }
        catch (BudgetUsedUpException)
        {
            status = RunStatus.BudgetReached;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception, map.Id);
        }
        finally
        {
            await runs.FinishAsync(run, status, round.Cost);
        }
    }

    /// <summary>Returns the person for whom it is time for a recap, or null when it is not.</summary>
    private string? FindReason(Map map, IReadOnlyList<ChatMessage> history, IReadOnlyList<AgentTrigger> triggers)
    {
        List<ChatMessage> news =
        [
            .. history.Reverse().TakeWhile(message => message.Kind != MessageKind.Summary).Reverse()
                .Where(message => message.Kind == MessageKind.Message),
        ];
        if (news.Count >= _options.RecapAfterMessages
            && triggers.LastOrDefault(trigger => trigger.Kind == AgentTriggerKind.Message) is { } last)
        {
            return last.UserId;
        }

        // What somebody wrote shows until when that person was there, so a reload gives no recap.
        return triggers
            .Where(trigger => trigger.Kind == AgentTriggerKind.PersonJoined
                && map.RoleOf(trigger.UserId) >= MapRole.Editor)
            .Select(trigger => trigger.UserId)
            .FirstOrDefault(userId => news.AsEnumerable().Reverse()
                .TakeWhile(message => message.Author.Kind != ActorKind.Human || message.Author.Id != userId)
                .Count() >= _options.RecapAfterMissedMessages);
    }

    private async Task WriteAsync(
        Round round, AgentDefinition facilitator, IReadOnlyList<ChatMessage> history,
        CancellationToken cancellationToken)
    {
        if (await services.Maps.GetStateAsync(round.TenantId, round.MapId, cancellationToken) is not { } state)
        {
            return;
        }

        using var activity = AgentTelemetry.StartAgent(facilitator, round, state.Phase);
        using var client = models.Connect(round, state.Phase, _options.LightDeployment, facilitator.Id);
        var documents = await services.Library.ListAsync(round.TenantId, round.MapId, cancellationToken);
        var outline = round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, _options.MaxMapTokens / 2));
        var response = await client.GetResponseAsync(
            [
                new AiMessage(ChatRole.System, Instructions),
                new AiMessage(
                    ChatRole.User,
                    $"{Situation.Describe(round, state, history, documents, services)}\n\nThe map:\n{outline}\n\n"
                    + $"The current phase is {state.Phase}.\n\nWrite the recap."),
            ],
            new ChatOptions
            {
                MaxOutputTokens = _options.RecapMaxOutputTokens,
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
            },
            cancellationToken);

        var now = services.TimeProvider.GetUtcNow();
        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, facilitator.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.Summary, response.Text, round.RunId, now,
                Cost: round.Cost),
            cancellationToken);
        if (posted.Value is { } message)
        {
            await services.Notifier.MessagePostedAsync(message.Message);
        }
    }

    [LoggerMessage(LogLevel.Warning, "The recap on map {MapId} could not be written.")]
    private partial void LogFailed(Exception exception, string mapId);
}
