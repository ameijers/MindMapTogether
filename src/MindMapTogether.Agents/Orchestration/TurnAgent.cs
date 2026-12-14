using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// An agent in the group chat of one round. Gives the agent the latest map before its turn, shows
/// what it writes, and posts the result in the chat of the map. The other agents only get to see its
/// message, not its tool calls.
/// </summary>
internal sealed partial class TurnAgent(
    AIAgent inner, ToolServices services, Round round, SpeakerTurn turn, TurnResult result, ILogger logger)
    : DelegatingAIAgent(inner)
{
    private const int FocusDepth = 2;

    protected override async Task<AgentResponse> RunCoreAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session = null,
        AgentRunOptions? options = null,
        CancellationToken cancellationToken = default) =>
        await RunCoreStreamingAsync(messages, session, options, cancellationToken)
            .ToAgentResponseAsync(cancellationToken);

    protected override async IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session = null,
        AgentRunOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (await TakeTurnAsync(messages, session, options, cancellationToken) is { } text)
        {
            yield return new AgentResponseUpdate(ChatRole.Assistant, text) { AgentId = Id, AuthorName = Name };
        }
    }

    /// <summary>Returns what the agent has said, or null when it has said nothing.</summary>
    private async Task<string?> TakeTurnAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session,
        AgentRunOptions? options,
        CancellationToken cancellationToken)
    {
        var writer = new MessageWriter(
            services.Notifier, services.TimeProvider, services.Options.StreamInterval, round, turn.Agent.Actor);
        try
        {
            if (await services.Maps.GetStateAsync(round.TenantId, round.MapId, cancellationToken) is not { } state)
            {
                round.HasFailed = true;
                return null;
            }

            using var activity = AgentTelemetry.Start("agent_turn", round, state.Phase, turn.Agent.Id);
            await writer.StartAsync();

            await foreach (var update in InnerAgent.RunStreamingAsync(
                [.. messages, new ChatMessage(ChatRole.User, DescribeTurn(state))], session, options,
                cancellationToken))
            {
                if (update.Contents.Any(content => content is FunctionCallContent))
                {
                    writer.StartNewPart();
                }

                if (!result.HasRaisedHand)
                {
                    await writer.AppendAsync(update.Text);
                }
            }

            return await PostAsync(writer, cancellationToken);
        }
        catch (Exception exception)
        {
            round.HasFailed = true;
            await writer.CancelAsync();
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            LogFailed(exception, turn.Agent.Id, round.MapId);
            await PostFailureAsync();
            return null;
        }
    }

    private async Task<string?> PostAsync(MessageWriter writer, CancellationToken cancellationToken)
    {
        if (result.HasRaisedHand)
        {
            await writer.CancelAsync();
            return null;
        }

        var text = writer.Text.Trim();
        if (text.Length == 0)
        {
            text = result switch
            {
                { Questions.Count: > 0 } => "I have a question for you.",
                { ProposalCount: > 0 } => "I have added some suggestions to the map.",
                _ => string.Empty,
            };
        }

        if (text.Length == 0)
        {
            // Most likely it has used up its tokens for thinking.
            LogNoAnswer(turn.Agent.Id, round.MapId);
            round.HasFailed = true;
            await writer.CancelAsync();
            await PostFailureAsync();
            return null;
        }

        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, turn.Agent.Actor,
            new NewAgentMessage(
                writer.MessageId, MessageKind.Message, text, round.RunId, writer.StartedAt, result.ProposedNodeIds,
                result.Questions.Count > 0 ? result.Questions : null),
            cancellationToken);
        if (posted.Value is not { } message)
        {
            // Switched off, or the map was deleted in the meantime.
            round.HasFailed = true;
            await writer.CancelAsync();
            return null;
        }

        await services.Notifier.MessagePostedAsync(message.Message);
        return message.Message.Content;
    }

    private async Task PostFailureAsync() =>
        await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
            round.TenantId, round.MapId, $"The {turn.Agent.Name} could not answer. Please try again in a moment.",
            round.RunId, CancellationToken.None));

    /// <summary>The last message before the agent answers: the map as it is now and what to do.</summary>
    private string DescribeTurn(MapState state)
    {
        var text = new StringBuilder("The map as it is now:\n")
            .Append(round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, services.Options.MaxMapTokens)))
            .Append('\n');

        foreach (var node in turn.FocusNodeIds.Select(state.FindActiveNode).OfType<Node>()
            .Where(node => node.Id != state.RootNodeId))
        {
            text.Append("\nThe conversation is about this branch:\n")
                .Append(round.Untrusted.Wrap(MapOutline.OfBranch(
                    state, node, round.Aliases, services.Options.MaxMapTokens / 4, FocusDepth)))
                .Append('\n');
        }

        text.Append("\nThe current phase is ").Append(state.Phase).Append(".\n");
        if (turn.IsNewMap)
        {
            text.Append("This map is new. Follow \"Starting a new map\".\n");
        }
        else if (turn.Task is { Length: > 0 } task)
        {
            text.Append("What is needed from you now:\n").Append(round.Untrusted.Wrap(task)).Append('\n');
        }

        return text.Append("It is your turn, ").Append(turn.Agent.Name).Append('.').ToString();
    }

    [LoggerMessage(LogLevel.Error, "Agent {Agent} failed on map {MapId}.")]
    private partial void LogFailed(Exception exception, string agent, string mapId);

    [LoggerMessage(LogLevel.Warning, "Agent {Agent} gave no answer on map {MapId}.")]
    private partial void LogNoAnswer(string agent, string mapId);
}
