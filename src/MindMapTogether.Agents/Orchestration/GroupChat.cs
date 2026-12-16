using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Lets agents speak one after the other, with the group chat of the Agent Framework.</summary>
internal sealed class GroupChat(ModelConnector models, ToolServices services, ILogger<GroupChat> logger)
{
    private readonly AgentRuntimeOptions _options = services.Options;

    /// <summary>
    /// Only for the lead of the phase, when it can work on branches; otherwise it is a normal turn.
    /// How many at once depends on how far the agents go on this map.
    /// </summary>
    public List<string> BranchesFor(
        Round round, MapState state, AgentDefinition agent, IReadOnlyList<string> aliases)
    {
        if (!agent.WorksOnBranches || agent.LeadsPhase != state.Phase)
        {
            return [];
        }

        var branches = aliases.Select(round.Aliases.Find).OfType<string>().Distinct(StringComparer.Ordinal)
            .Where(id => id != state.RootNodeId && state.FindActiveNode(id) is { } node
                && round.Work?.Covers(state, node) is not false)
            .Take(_options.For(round.Map.Settings.Reach).ParallelBranches).ToList();
        return branches.Count > 1 ? branches : [];
    }

    /// <summary>Returns when everybody has had a turn, or when one of them could not answer.</summary>
    public async Task SpeakAsync(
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
                // More room when the agents go further: more suggestions, in more levels.
                MaxOutputTokens = turn.Agent.MaxOutputTokens * _options.For(round.Map.Settings.Reach).OutputFactor,
                Reasoning = turn.Agent.ReasoningEffort is { } effort ? new ReasoningOptions { Effort = effort } : null,

                Tools = tools.Create(name =>

                    // Nobody is there to answer during a run.
                    (round.Work is null || !AgentToolbox.ForPeople.Contains(name))

                    // Who works on one of several branches does not speak for the whole agent.
                    && (branch is null || name != AgentToolbox.RaiseHand)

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
}
