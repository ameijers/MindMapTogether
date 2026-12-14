using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;
using MapMessage = MindMapTogether.Domain.Chat.ChatMessage;
using RunStatus = MindMapTogether.Domain.Runs.RunStatus;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Why agents should look at a map.</summary>
/// <param name="UserId">Who created the map or sent the message.</param>
/// <param name="MessageId">The message to react to; null for a new map.</param>
public sealed record AgentTrigger(string TenantId, string MapId, string UserId, string? MessageId = null);

/// <summary>
/// One round: decides which agents react and lets them speak, with the group chat of the Agent
/// Framework. A round is stored as an interactive run, to which its suggestions and tokens belong.
/// </summary>
internal sealed partial class RoundRunner(
    AgentRegistry registry,
    AgentRuntimeOptions options,
    IChatModelFactory models,
    SpeakerChooser chooser,
    IMapRepository maps,
    IChatRepository messages,
    IRunRepository runs,
    IUsageRepository usage,
    OperationEngine engine,
    ChatService chat,
    IMapNotifier notifier,
    TimeProvider timeProvider,
    ILogger<RoundRunner> logger)
{
    private const int MaxFocusNodes = 3;

    private readonly ToolServices _tools = new(maps, engine, chat, notifier, options, timeProvider);

    /// <param name="triggers">All for the same map.</param>
    /// <param name="handled">Ids of messages that earlier rounds have reacted to. This round adds its own.</param>
    public async Task RunAsync(
        IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, CancellationToken stoppingToken)
    {
        using var limit = new CancellationTokenSource(options.MaxRoundTime, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, limit.Token);
        var cancellationToken = either.Token;

        var (tenantId, mapId, userId, _) = triggers[^1];
        var map = await maps.GetAsync(tenantId, mapId, cancellationToken);
        var state = await maps.GetStateAsync(tenantId, mapId, cancellationToken);
        if (map is null || state is null)
        {
            return;
        }

        var agents = registry.EnabledOn(map);
        var history = await messages.GetLatestAsync(
            tenantId, mapId, before: null, options.MaxHistoryMessages, cancellationToken);
        var news = NewsIn(history, triggers, handled, map);
        handled.UnionWith(news.Select(message => message.Id));

        // Somebody can be so quick that the first message is there before the welcome.
        var isNewMap = triggers.Any(trigger => trigger.MessageId is null);
        var order = isNewMap
            ? new SpeakingOrder([.. agents.Where(agent => agent.Id == AgentRegistry.FacilitatorId)], [])
            : ChatRules.Decide(news, agents);
        if (order is { Speakers.Count: 0, LetFacilitatorChoose: false })
        {
            return;
        }

        var round = new Round(Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(), userId, map);
        var run = new AgentRun(
            round.RunId, tenantId, mapId, RunMode.Interactive, RoundsRequested: 1, RoundsCompleted: 0,
            map.Settings.RunBudget, CostSoFar: 0, AcceptancePolicy.ReviewAtCheckpoint, FocusNodeId: null,
            RunStatus.Running, userId, timeProvider.GetUtcNow(), EndedAt: null);
        await runs.SaveAsync(tenantId, run, cancellationToken);

        var status = RunStatus.Failed;
        using var activity = AgentTelemetry.Start("agent_round", round, state.Phase);
        try
        {
            var conversation = DescribeConversation(round, state, history);
            var focus = news.SelectMany(message => message.LinkedNodeIds)
                .Distinct(StringComparer.Ordinal).Take(MaxFocusNodes).ToList();
            var turns = order.LetFacilitatorChoose
                ? await ChooseAsync(round, state, conversation, agents, focus, cancellationToken)
                : [.. order.Speakers.Select(agent => new SpeakerTurn(agent, Task: null, isNewMap, focus))];

            if (turns.Count > 0)
            {
                await SpeakAsync(round, state.Phase, turns, conversation, cancellationToken);
            }

            foreach (var agent in order.RaisedHands)
            {
                await RaiseHandAsync(round, agent, cancellationToken);
            }

            status = round.HasFailed ? RunStatus.Failed : RunStatus.Completed;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            status = RunStatus.Stopped;
            throw;
        }
        catch (Exception exception)
        {
            // Including a round that took too long.
            LogFailed(exception, mapId);
            await notifier.MessagePostedAsync(await chat.PostNoticeAsync(
                tenantId, mapId, "The agents could not answer. Please try again in a moment.", round.RunId,
                CancellationToken.None));
        }
        finally
        {
            await runs.SaveAsync(
                tenantId,
                run with
                {
                    Status = status,
                    RoundsCompleted = status == RunStatus.Completed ? 1 : 0,
                    EndedAt = timeProvider.GetUtcNow(),
                },
                CancellationToken.None);
        }
    }

    /// <summary>
    /// What people have said that nobody has reacted to yet. Viewers can chat, but do not start
    /// agents: those cost money and change the map.
    /// </summary>
    private static List<MapMessage> NewsIn(
        IReadOnlyList<MapMessage> history, IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, Map map)
    {
        var first = triggers.Select(trigger => trigger.MessageId).OfType<string>().Min(StringComparer.Ordinal);
        return first is null
            ? []
            : [.. history.Where(message =>
                string.CompareOrdinal(message.Id, first) >= 0
                && message.Author.Kind == ActorKind.Human
                && map.RoleOf(message.Author.Id) >= MapRole.Editor
                && !handled.Contains(message.Id))];
    }

    private async Task<IReadOnlyList<SpeakerTurn>> ChooseAsync(
        Round round, MapState state, string conversation, IReadOnlyList<AgentDefinition> agents,
        IReadOnlyList<string> focus, CancellationToken cancellationToken)
    {
        using var client = Connect(round, state.Phase, options.SpeakerChoiceDeployment, AgentRegistry.FacilitatorId);
        var outline = round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, options.MaxMapTokens / 2));
        var chosen = await chooser.ChooseAsync(
            client, $"{conversation}\n\nThe map:\n{outline}\n\nThe current phase is {state.Phase}.", agents,
            cancellationToken);
        return [.. chosen.Select(item => new SpeakerTurn(item.Agent, item.Task, IsNewMap: false, focus))];
    }

    private async Task SpeakAsync(
        Round round, Phase phase, IReadOnlyList<SpeakerTurn> turns, string conversation,
        CancellationToken cancellationToken)
    {
        var clients = turns.Select(turn => new ChatClientBuilder(
                Connect(round, phase, turn.Agent.Deployment, turn.Agent.Id))
            .UseFunctionInvocation(configure: client =>
                client.MaximumIterationsPerRequest = options.MaxModelCallsPerTurn - 1)
            .Build()).ToList();
        try
        {
            var workflow = AgentWorkflowBuilder
                .CreateGroupChatBuilderWith(agents => new FacilitatorManager(agents, round))
                .AddParticipants(turns.Zip(clients, (turn, client) => CreateSpeaker(round, turn, client)))
                .Build();

            await using var run = await InProcessExecution.RunStreamingAsync(
                workflow, new List<ChatMessage> { new(ChatRole.User, conversation) },
                cancellationToken: cancellationToken);
            await run.TrySendMessageAsync(new TurnToken(emitEvents: false));
            await foreach (var item in run.WatchStreamAsync(cancellationToken))
            {
                if (item is WorkflowErrorEvent { Exception: { } exception })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("The group chat of the agents failed.", exception);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            clients.ForEach(client => client.Dispose());
        }
    }

    private TurnAgent CreateSpeaker(Round round, SpeakerTurn turn, IChatClient client)
    {
        var result = new TurnResult();
        var agent = new ChatClientAgent(client, new ChatClientAgentOptions
        {
            Id = turn.Agent.Id,
            Name = turn.Agent.Name,
            Description = turn.Agent.Role,
            ChatOptions = new ChatOptions
            {
                Instructions = turn.Agent.Instructions,
                MaxOutputTokens = turn.Agent.MaxOutputTokens,
                Reasoning = turn.Agent.ReasoningEffort is { } effort ? new ReasoningOptions { Effort = effort } : null,
                Tools = new AgentToolbox(_tools, round, turn.Agent, result).Create(),
            },
        });

        // Without the texts: telemetry says that an agent was called, not what people wrote.
        return new TurnAgent(
            agent.AsBuilder()
                .UseOpenTelemetry(AgentTelemetry.SourceName, telemetry => telemetry.EnableSensitiveData = false)
                .Build(),
            _tools, round, turn, result, logger);
    }

    /// <summary>A client that traces and records every single call, also when tools are used in between.</summary>
    private IChatClient Connect(Round round, Phase phase, string deployment, string agentName) =>
        new ChatClientBuilder(new UsageRecordingChatClient(
                models.Create(deployment), usage, timeProvider, logger, round, agentName, deployment, phase))
            .UseOpenTelemetry(sourceName: AgentTelemetry.SourceName, configure: telemetry =>
                telemetry.EnableSensitiveData = false)
            .Build();

    /// <summary>For an agent that was mentioned after two others.</summary>
    private async Task RaiseHandAsync(Round round, AgentDefinition agent, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var posted = await chat.PostAsAgentAsync(
            round.TenantId, round.MapId, agent.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.HandRaise,
                "You mentioned me too. Give me the floor and I will answer.", round.RunId, now),
            cancellationToken);
        if (posted.Value is { } message)
        {
            await notifier.MessagePostedAsync(message.Message);
        }
    }

    private string DescribeConversation(Round round, MapState state, IReadOnlyList<MapMessage> history)
    {
        var map = round.Map;
        var people = string.Join(", ", map.Members.Select(member => UntrustedText.OneLine(member.DisplayName)));
        var goal = map.Goal.Length > 0 ? map.Goal : "(not given)";
        return $"""
            {round.Untrusted.Explanation}

            About the map:
            {round.Untrusted.Wrap($"Title: {UntrustedText.OneLine(map.Title)}\nGoal: {goal}\nPeople: {people}")}
            The outcome should be: {map.OutcomeType}.

            The last part of the conversation, oldest message first:
            {round.Untrusted.Wrap(Transcript.Write(history, state, round.Aliases, options.MaxHistoryTokens))}
            """;
    }

    [LoggerMessage(LogLevel.Error, "The agents could not finish their round on map {MapId}.")]
    private partial void LogFailed(Exception exception, string mapId);
}
