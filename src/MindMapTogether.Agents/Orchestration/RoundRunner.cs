using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;
using MapMessage = MindMapTogether.Domain.Chat.ChatMessage;
using RunStatus = MindMapTogether.Domain.Runs.RunStatus;

namespace MindMapTogether.Agents.Orchestration;

public enum AgentTriggerKind
{
    /// <summary>The Facilitator welcomes people to a new map.</summary>
    NewMap,

    Message,

    /// <summary>The agent that leads the new phase starts.</summary>
    PhaseChanged,

    /// <summary>Somebody opened the map, and may have missed something.</summary>
    PersonJoined,

    /// <summary>The Facilitator suggests the first branches from a document.</summary>
    DocumentDraft,
}

/// <summary>Why agents should look at a map.</summary>
/// <param name="UserId">The person who did something.</param>
/// <param name="MessageId">The message to react to; null for the other kinds.</param>
/// <param name="DocumentId">The document to make a draft from; null for the other kinds.</param>
public sealed record AgentTrigger(
    string TenantId, string MapId, string UserId, AgentTriggerKind Kind, string? MessageId = null,
    string? DocumentId = null);

/// <summary>
/// One round: decides which agents react and lets them speak, with the group chat of the Agent
/// Framework. A round is stored as an interactive run, to which its suggestions and tokens belong.
/// </summary>
internal sealed partial class RoundRunner(
    AgentRegistry registry,
    ModelConnector models,
    RunRecorder runs,
    SpeakerChooser chooser,
    RecapWriter recaps,
    IChatRepository messages,
    ToolServices services,
    ILogger<RoundRunner> logger)
{
    private const int MaxFocusNodes = 3;

    private readonly AgentRuntimeOptions _options = services.Options;

    /// <param name="triggers">All for the same map.</param>
    /// <param name="handled">Ids of messages that earlier rounds have reacted to. This round adds its own.</param>
    public async Task RunAsync(
        IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, CancellationToken stoppingToken)
    {
        var last = triggers[^1];
        if (await services.Maps.GetAsync(last.TenantId, last.MapId, stoppingToken) is { } map
            && await ReactAsync(map, triggers, handled, stoppingToken))
        {
            await recaps.WriteWhenDueAsync(map, triggers, stoppingToken);
        }
    }

    /// <summary>Returns false when something went wrong.</summary>
    private async Task<bool> ReactAsync(
        Map map, IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, CancellationToken stoppingToken)
    {
        using var limit = new CancellationTokenSource(_options.MaxRoundTime, services.TimeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, limit.Token);
        var cancellationToken = either.Token;

        if (await services.Maps.GetStateAsync(map.TenantId, map.Id, cancellationToken) is not { } state)
        {
            return false;
        }

        var agents = registry.EnabledOn(map);
        var history = await messages.GetLatestAsync(
            map.TenantId, map.Id, before: null, _options.MaxHistoryMessages, cancellationToken);
        var news = NewsIn(history, triggers, handled, map);
        handled.UnionWith(news.Select(message => message.Id));
        var documents = await services.Library.ListAsync(map.TenantId, map.Id, cancellationToken);
        var draft = await FindDraftAsync(triggers, agents, cancellationToken);

        // Somebody can be so quick that the first message is there before the welcome.
        var isNewMap = triggers.Any(trigger => trigger.Kind == AgentTriggerKind.NewMap);
        var order = isNewMap
            ? new SpeakingOrder([.. agents.Where(agent => agent.Id == AgentRegistry.FacilitatorId)], [])
            : ChatRules.Decide(news, agents);

        // Somebody who mentions an agent goes first. Otherwise the new phase is what people want to see.
        var lead = order.Speakers.Count == 0 && triggers.Any(trigger => trigger.Kind == AgentTriggerKind.PhaseChanged)
            ? LeadThatStarts(state.Phase, agents, documents.Count > 0)
            : null;
        if (draft is null && lead is null && order is { Speakers.Count: 0, LetFacilitatorChoose: false })
        {
            return true;
        }

        var run = await runs.StartAsync(map, triggers[^1].UserId, RunMode.Interactive, cancellationToken);
        using var round = new Round(run.Id, run.StartedBy, map);
        var status = RunStatus.Failed;
        using var activity = AgentTelemetry.Start("agent_round", round, state.Phase);
        try
        {
            var conversation = Situation.Describe(round, state, history, documents, _options);
            var focus = news.SelectMany(message => message.LinkedNodeIds)
                .Distinct(StringComparer.Ordinal).Take(MaxFocusNodes).ToList();
            IReadOnlyList<SpeakerTurn> turns = lead is not null
                ? [new SpeakerTurn(lead, Task: null, TurnReason.PhaseChanged, [], BranchesToStartWith(state, lead))]
                : order.LetFacilitatorChoose
                    ? await ChooseAsync(round, state, conversation, agents, focus, cancellationToken)
                    : [.. order.Speakers.Select(agent => new SpeakerTurn(
                        agent, Task: null, isNewMap ? TurnReason.NewMap : TurnReason.Message, focus, []))];
            if (draft is not null)
            {
                // Two agents per round, and each of them once.
                turns = [draft, .. turns.Where(turn => turn.Agent.Id != draft.Agent.Id).Take(1)];
            }

            if (turns.Count > 0)
            {
                await SpeakAsync(round, state, turns, conversation, cancellationToken);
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
            LogFailed(exception, map.Id);
            await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
                map.TenantId, map.Id, "The agents could not answer. Please try again in a moment.", round.RunId,
                CancellationToken.None));
        }
        finally
        {
            await runs.FinishAsync(run, status);
        }

        return status == RunStatus.Completed;
    }

    /// <summary>The turn for a first draft, when somebody asked for one and the document is still there.</summary>
    private async Task<SpeakerTurn?> FindDraftAsync(
        IReadOnlyList<AgentTrigger> triggers, IReadOnlyList<AgentDefinition> agents,
        CancellationToken cancellationToken)
    {
        var trigger = triggers.LastOrDefault(item => item is { Kind: AgentTriggerKind.DocumentDraft, DocumentId: not null });
        if (trigger is null)
        {
            return null;
        }

        if (agents.FirstOrDefault(agent => agent.Id == AgentRegistry.FacilitatorId) is not { } facilitator)
        {
            await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
                trigger.TenantId, trigger.MapId, "The Facilitator makes the first draft, but is switched off for this map.",
                runId: null, cancellationToken));
            return null;
        }

        return await services.Library.ReadAsync(
            trigger.TenantId, trigger.MapId, trigger.DocumentId!, cancellationToken) is { } document
            ? new SpeakerTurn(facilitator, Task: null, TurnReason.DocumentDraft, [], [], document)
            : null;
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

    /// <summary>
    /// The agent that starts by itself in a new phase. Not the Facilitator, who has already helped to
    /// start the map, and not somebody who has nothing to work with yet.
    /// </summary>
    private static AgentDefinition? LeadThatStarts(
        Phase phase, IReadOnlyList<AgentDefinition> agents, bool hasDocuments) =>
        agents.FirstOrDefault(agent => agent.LeadsPhase == phase
            && agent.Id != AgentRegistry.FacilitatorId
            && (hasDocuments || !agent.NeedsDocuments));

    /// <summary>When ideas are wanted: the main branches with the least in them.</summary>
    private List<string> BranchesToStartWith(MapState state, AgentDefinition lead)
    {
        List<string> branches = lead.LeadsPhase == Phase.Diverge
            ? [.. state.ChildrenOf(state.RootNodeId)
                .OrderBy(node => state.BranchOf(node).Count).ThenBy(node => node.Order)
                .Take(_options.MaxParallelBranches).Select(node => node.Id)]
            : [];
        return branches.Count > 1 ? branches : [];
    }

    private async Task<IReadOnlyList<SpeakerTurn>> ChooseAsync(
        Round round, MapState state, string conversation, IReadOnlyList<AgentDefinition> agents,
        IReadOnlyList<string> focus, CancellationToken cancellationToken)
    {
        using var client = models.Connect(
            round, state.Phase, _options.LightDeployment, AgentRegistry.FacilitatorId);
        var outline = round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, _options.MaxMapTokens / 2));
        var lead = agents.FirstOrDefault(agent => agent.LeadsPhase == state.Phase);
        var chosen = await chooser.ChooseAsync(
            client,
            $"{conversation}\n\nThe map:\n{outline}\n\nThe current phase is {state.Phase}."
                + (lead is null ? null : $" The {lead.Name} has the lead in it."),
            agents, cancellationToken);
        return [.. chosen.Select(item => new SpeakerTurn(
            item.Agent, item.Task, TurnReason.Message, focus, BranchesFor(round, state, item.Agent, item.Branches)))];
    }

    /// <summary>Only for many ideas in the phase that is meant for that; otherwise it is a normal turn.</summary>
    private List<string> BranchesFor(
        Round round, MapState state, AgentDefinition agent, IReadOnlyList<string> aliases)
    {
        if (state.Phase != Phase.Diverge || agent.LeadsPhase != Phase.Diverge)
        {
            return [];
        }

        var branches = aliases.Select(round.Aliases.Find).OfType<string>().Distinct(StringComparer.Ordinal)
            .Where(id => id != state.RootNodeId && state.FindActiveNode(id) is not null)
            .Take(_options.MaxParallelBranches).ToList();
        return branches.Count > 1 ? branches : [];
    }

    private async Task SpeakAsync(
        Round round, MapState state, IReadOnlyList<SpeakerTurn> turns, string conversation,
        CancellationToken cancellationToken)
    {
        var clients = new List<IChatClient>();
        try
        {
            var speakers = turns.Select(turn => CreateSpeaker(round, state, turn, clients)).ToList();
            var workflow = AgentWorkflowBuilder
                .CreateGroupChatBuilderWith(agents => new FacilitatorManager(agents, round))
                .AddParticipants(speakers)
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

    private TurnAgent CreateSpeaker(Round round, MapState state, SpeakerTurn turn, List<IChatClient> clients)
    {
        var branches = turn.BranchIds.Select(state.FindActiveNode).OfType<Node>().ToList();
        return new TurnAgent(
            branches.Count > 1
                ? [.. branches.Select(branch => CreatePart(round, state.Phase, turn, branch, clients))]
                : [CreatePart(round, state.Phase, turn, branch: null, clients)],
            services, round, turn, logger);
    }

    private TurnPart CreatePart(
        Round round, Phase phase, SpeakerTurn turn, Node? branch, List<IChatClient> clients)
    {
        var client = new ChatClientBuilder(models.Connect(round, phase, turn.Agent.Deployment, turn.Agent.Id))
            .UseFunctionInvocation(configure: invoking =>
                invoking.MaximumIterationsPerRequest = _options.MaxModelCallsPerTurn - 1)
            .Build();
        clients.Add(client);

        var result = new TurnResult();
        var tools = new AgentToolbox(services, round, turn.Agent, result);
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

                // Who works on one of several branches does not speak for the whole agent.
                Tools = branch is null ? tools.Create() : tools.Create(except: AgentToolbox.RaiseHand),
            },
        });

        // Without the texts: telemetry says that an agent was called, not what people wrote.
        return new TurnPart(
            agent.AsBuilder()
                .UseOpenTelemetry(AgentTelemetry.SourceName, telemetry => telemetry.EnableSensitiveData = false)
                .Build(),
            result, branch);
    }

    /// <summary>For an agent that was mentioned after two others.</summary>
    private async Task RaiseHandAsync(Round round, AgentDefinition agent, CancellationToken cancellationToken)
    {
        var now = services.TimeProvider.GetUtcNow();
        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, agent.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.HandRaise,
                "You mentioned me too. Give me the floor and I will answer.", round.RunId, now),
            cancellationToken);
        if (posted.Value is { } message)
        {
            await services.Notifier.MessagePostedAsync(message.Message);
        }
    }

    [LoggerMessage(LogLevel.Error, "The agents could not finish their round on map {MapId}.")]
    private partial void LogFailed(Exception exception, string mapId);
}
