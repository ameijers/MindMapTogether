using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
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

    /// <summary>The owner has allowed the internet. Whoever was waiting for sources can start.</summary>
    InternetSwitchedOn,

    /// <summary>Somebody accepted or rejected a suggestion. After the last one, the Facilitator says what is next.</summary>
    SuggestionReviewed,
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
    private const int MaxReviewedLabels = 8;

    private readonly AgentRuntimeOptions _options = services.Options;

    /// <param name="triggers">All for the same map.</param>
    /// <param name="handled">Ids of messages that earlier rounds have reacted to. This round adds its own.</param>
    public async Task RunAsync(
        IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, CancellationToken stoppingToken)
    {
        var last = triggers[^1];
        var reaction = Reaction.Failed;
        Map? map;
        try
        {
            map = await services.Maps.GetAsync(last.TenantId, last.MapId, stoppingToken);
            if (map is not null)
            {
                reaction = await ReactAsync(map, triggers, handled, stoppingToken);
            }
        }
        finally
        {
            // In any case, or people would wait for somebody who does not come.
            await services.Notifier.TeamStatusChangedAsync(new TeamStatus(
                last.TenantId, last.MapId, TeamActivity.Idle, HasNothingToAdd: reaction == Reaction.NothingToAdd));
        }

        if (map is not null && reaction != Reaction.Failed)
        {
            await recaps.WriteWhenDueAsync(map, triggers, stoppingToken);
        }
    }

    private enum Reaction { Failed, Done, NothingToAdd }

    private async Task<Reaction> ReactAsync(
        Map map, IReadOnlyList<AgentTrigger> triggers, ISet<string> handled, CancellationToken stoppingToken)
    {
        using var limit = new CancellationTokenSource(_options.MaxRoundTime, services.TimeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, limit.Token);
        var cancellationToken = either.Token;

        if (await services.Maps.GetStateAsync(map.TenantId, map.Id, cancellationToken) is not { } state)
        {
            return Reaction.Failed;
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
        var sources = new SourcesOnMap(documents.Count > 0, services.CanSearchWeb(map), services.Web.IsAvailable);
        var isNewPhase = !isNewMap && triggers.Any(trigger => trigger.Kind == AgentTriggerKind.PhaseChanged);
        var hasNewSource = triggers.Any(trigger => trigger.Kind == AgentTriggerKind.InternetSwitchedOn);
        var lead = order.Speakers.Count == 0 && (isNewPhase || hasNewSource)
            ? LeadThatStarts(state.Phase, agents, sources.Any)
            : null;
        if (!isNewPhase && lead is { NeedsSources: false })
        {
            // Was already at work without the internet.
            lead = null;
        }

        var review = triggers.Any(trigger => trigger.Kind == AgentTriggerKind.SuggestionReviewed)
            && triggers.All(trigger => trigger.Kind is AgentTriggerKind.SuggestionReviewed or AgentTriggerKind.PersonJoined)
                ? FindReview(state, history, agents)
                : null;
        if (draft is null && lead is null && review is null && !isNewPhase
            && order is { Speakers.Count: 0, LetFacilitatorChoose: false })
        {
            return Reaction.Done;
        }

        var hasNothingToAdd = false;

        var run = await runs.StartAsync(map, triggers[^1].UserId, RunMode.Interactive, cancellationToken);
        using var round = new Round(run.Id, run.StartedBy, map);
        var status = RunStatus.Failed;
        using var activity = AgentTelemetry.Start("agent_round", round, state.Phase);
        try
        {
            if (isNewPhase)
            {
                await IntroducePhaseAsync(round, agents, PhaseIntroduction.Write(state.Phase, lead?.Name, sources), cancellationToken);
            }

            var conversation = Situation.Describe(round, state, history, documents, services);
            var focus = news.SelectMany(message => message.LinkedNodeIds)
                .Distinct(StringComparer.Ordinal).Take(MaxFocusNodes).ToList();
            IReadOnlyList<SpeakerTurn> turns = review is not null
                ? [review]
                : lead is not null
                ? [new SpeakerTurn(
                    lead, Task: null, isNewPhase ? TurnReason.PhaseChanged : TurnReason.InternetSwitchedOn, [],
                    BranchesToStartWith(state, lead))]
                : order.LetFacilitatorChoose
                    ? await ChooseAsync(round, state, conversation, agents, focus, cancellationToken)
                    : [.. order.Speakers.Select(agent => new SpeakerTurn(
                        agent, Task: null, isNewMap ? TurnReason.NewMap : TurnReason.Message, focus, []))];
            if (draft is not null)
            {
                // Two agents per round, and each of them once.
                turns = [draft, .. turns.Where(turn => turn.Agent.Id != draft.Agent.Id).Take(1)];
            }

            hasNothingToAdd = turns.Count == 0 && order.LetFacilitatorChoose;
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

        return status != RunStatus.Completed ? Reaction.Failed
            : hasNothingToAdd ? Reaction.NothingToAdd
            : Reaction.Done;
    }

    /// <summary>By the Facilitator, or by the app when the Facilitator is switched off.</summary>
    private async Task IntroducePhaseAsync(
        Round round, IReadOnlyList<AgentDefinition> agents, string text, CancellationToken cancellationToken)
    {
        if (agents.FirstOrDefault(agent => agent.Id == AgentRegistry.FacilitatorId) is not { } facilitator)
        {
            await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
                round.TenantId, round.MapId, text, round.RunId, cancellationToken));
            return;
        }

        await PostAsync(round, facilitator, MessageKind.Message, text, cancellationToken);
    }

    /// <summary>
    /// The reaction of the Facilitator when people have decided about all suggestions, or null when it is
    /// not time for that. Without it, the conversation stops where people did what they were asked.
    /// </summary>
    private SpeakerTurn? FindReview(
        MapState state, IReadOnlyList<MapMessage> history, IReadOnlyList<AgentDefinition> agents)
    {
        // An open suggestion for the next phase is a next step already.
        if (state.Nodes.Values.Any(node => node.IsActive() && node.Status == SuggestionStatus.Proposed)
            || state.Edges.Values.Any(edge => edge.IsActive() && edge.Status == SuggestionStatus.Proposed)
            || state.ProposedChanges.Values.Any(change => change.Status == SuggestionStatus.Proposed)
            || agents.FirstOrDefault(agent => agent.Id == AgentRegistry.FacilitatorId) is not { } facilitator)
        {
            return null;
        }

        // Once is enough, also when somebody changes their mind about a suggestion.
        var last = history.LastOrDefault(message => message.Kind != MessageKind.System);
        if (last is { Kind: MessageKind.Message, LinkedNodeIds.Count: 0 } && last.Author.Id == facilitator.Id)
        {
            return null;
        }

        var runId = history.Select(message => message.RunId).LastOrDefault(id => id is not null
            && (state.Nodes.Values.Any(node => node.RunId == id)
                || state.Edges.Values.Any(edge => edge.RunId == id)
                || state.ProposedChanges.Values.Any(change => change.RunId == id)));
        if (runId is null)
        {
            return null;
        }

        var nodes = state.Nodes.Values.Where(node => node.RunId == runId).OrderBy(node => node.Id, StringComparer.Ordinal).ToList();
        var others = state.Edges.Values.Where(edge => edge.RunId == runId).Select(edge => edge.Status)
            .Concat(state.ProposedChanges.Values.Where(change => change.RunId == runId).Select(change => change.Status))
            .ToList();
        var summary = $"""
            Accepted nodes: {Labels(SuggestionStatus.Accepted)}
            Rejected nodes: {Labels(SuggestionStatus.Rejected)}
            Other changes: {others.Count(status => status == SuggestionStatus.Accepted)} accepted, {others.Count(status => status == SuggestionStatus.Rejected)} rejected
            """;

        // A short reaction, so the light model is good enough for it.
        return new SpeakerTurn(
            facilitator with { Deployment = _options.LightDeployment }, summary, TurnReason.SuggestionsReviewed, [], []);

        string Labels(SuggestionStatus status)
        {
            var labels = nodes.Where(node => node.Status == status).Select(node => UntrustedText.OneLine(node.Label)).ToList();
            return labels.Count == 0 ? "none"
                : labels.Count <= MaxReviewedLabels ? string.Join("; ", labels)
                : $"{string.Join("; ", labels.Take(MaxReviewedLabels))}; and {labels.Count - MaxReviewedLabels} more";
        }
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
        Phase phase, IReadOnlyList<AgentDefinition> agents, bool hasSources) =>
        agents.FirstOrDefault(agent => agent.LeadsPhase == phase
            && agent.Id != AgentRegistry.FacilitatorId
            && (hasSources || !agent.NeedsSources));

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
        await services.Notifier.TeamStatusChangedAsync(
            new TeamStatus(round.TenantId, round.MapId, TeamActivity.Choosing));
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
            var speakers = turns.Select((turn, index) => CreateSpeaker(
                round, state, turn, [.. turns.Skip(index + 1).Select(next => next.Agent.Actor)], clients)).ToList();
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

    private TurnAgent CreateSpeaker(
        Round round, MapState state, SpeakerTurn turn, IReadOnlyList<Actor> next, List<IChatClient> clients)
    {
        var branches = turn.BranchIds.Select(state.FindActiveNode).OfType<Node>().ToList();
        return new TurnAgent(
            branches.Count > 1
                ? [.. branches.Select(branch => CreatePart(round, state.Phase, turn, branch, clients))]
                : [CreatePart(round, state.Phase, turn, branch: null, clients)],
            services, round, turn, next, logger);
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

                Tools = tools.Create(name =>

                    // Who works on one of several branches does not speak for the whole agent.
                    (branch is null || name != AgentToolbox.RaiseHand)

                    // After a review, new suggestions would only start the next one.
                    && (turn.Reason != TurnReason.SuggestionsReviewed || name == AgentToolbox.SetPhase)),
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
    private Task RaiseHandAsync(Round round, AgentDefinition agent, CancellationToken cancellationToken) =>
        PostAsync(
            round, agent, MessageKind.HandRaise, "You mentioned me too. Give me the floor and I will answer.",
            cancellationToken);

    /// <summary>A fixed text, that no model has to write.</summary>
    private async Task PostAsync(
        Round round, AgentDefinition agent, MessageKind kind, string text, CancellationToken cancellationToken)
    {
        var now = services.TimeProvider.GetUtcNow();
        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, agent.Actor,
            new NewAgentMessage(Guid.CreateVersion7(now).ToString(), kind, text, round.RunId, now),
            cancellationToken);
        if (posted.Value is { } message)
        {
            await services.Notifier.MessagePostedAsync(message.Message);
        }
    }

    [LoggerMessage(LogLevel.Error, "The agents could not finish their round on map {MapId}.")]
    private partial void LogFailed(Exception exception, string mapId);
}
