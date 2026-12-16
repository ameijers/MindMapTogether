using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// An agent in the group chat of one round. Gives the agent the latest map before its turn, shows
/// what it writes, and posts the result in the chat of the map, or in the report of a run. The other
/// agents only get to see its message, not its tool calls.
/// </summary>
internal sealed partial class TurnAgent(
    IReadOnlyList<TurnPart> parts, ToolServices services, Round round, SpeakerTurn turn,
    IReadOnlyList<Actor> next, ILogger logger)
    : DelegatingAIAgent(parts[0].Agent)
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
        var started = services.TimeProvider.GetTimestamp();
        var succeeded = false;
        try
        {
            if (await services.Maps.GetStateAsync(round.TenantId, round.MapId, cancellationToken) is not { } state)
            {
                round.HasFailed = true;
                return null;
            }

            using var activity = AgentTelemetry.Start("agent_turn", round, state.Phase, turn.Agent.Id);
            await services.Notifier.TeamStatusChangedAsync(new TeamStatus(
                round.TenantId, round.MapId, TeamActivity.Working, turn.Agent.Actor, next));
            await writer.StartAsync();

            var conversation = MarkOthers(messages);
            var result = parts[0].Result;
            if (parts.Count > 1)
            {
                result = await WorkAtTheSameTimeAsync(writer, conversation, state, options, cancellationToken);
            }
            else
            {
                await foreach (var update in InnerAgent.RunStreamingAsync(
                    [.. conversation, new ChatMessage(ChatRole.User, DescribeTurn(state, branch: null))], session, options,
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
            }

            var text = await PostAsync(writer, result, cancellationToken);
            await ReportOutdatedAsync(result);
            succeeded = true;
            return text;
        }
        catch (Exception exception)
        {
            await writer.CancelAsync();
            if (cancellationToken.IsCancellationRequested)
            {
                round.HasFailed = true;
                throw;
            }

            if (round.UsedUp is not null)
            {
                // Whoever started the round tells people about the budget.
                round.HasFailed = true;
                return null;
            }

            LogFailed(exception, turn.Agent.Id, round.MapId);
            await ReportFailureAsync();
            return null;
        }
        finally
        {
            AppMetrics.TurnTaken(turn.Agent.Id, services.TimeProvider.GetElapsedTime(started), succeeded);
        }
    }

    /// <summary>
    /// What the other agents said in this round is content as well: an agent can repeat an order that
    /// it read in a document or on a web page. Only our own description of the situation, which
    /// starts by explaining the markers, is not. The workflow decides the roles, so they don't tell.
    /// </summary>
    private List<ChatMessage> MarkOthers(IEnumerable<ChatMessage> messages) =>
    [
        .. messages.Select(message => message.Text is { Length: > 0 } text
            && !text.StartsWith(round.Untrusted.Explanation, StringComparison.Ordinal)
                ? new ChatMessage(message.Role, round.Untrusted.Wrap(text)) { AuthorName = message.AuthorName }
                : message),
    ];

    /// <summary>
    /// One model call per branch, and together one message: people see one agent that did a lot. One
    /// branch that fails does not spoil the others.
    /// </summary>
    private async Task<TurnResult> WorkAtTheSameTimeAsync(
        MessageWriter writer, IEnumerable<ChatMessage> messages, MapState state, AgentRunOptions? options,
        CancellationToken cancellationToken)
    {
        var conversation = messages.ToList();
        var answers = await Task.WhenAll(parts.Select(async part =>
        {
            try
            {
                var response = await part.Agent.RunAsync(
                    [.. conversation, new ChatMessage(ChatRole.User, DescribeTurn(state, part.Branch))],
                    session: null, options, cancellationToken);
                return (part, Text: UntrustedText.OneLine(response.Text), Error: (Exception?)null);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                if (round.UsedUp is null)
                {
                    LogFailed(exception, turn.Agent.Id, round.MapId);
                }

                return (part, Text: string.Empty, Error: exception);
            }
        }));
        if (answers.All(answer => answer.Error is not null))
        {
            throw new InvalidOperationException("None of the branches worked.", answers[0].Error);
        }

        var total = new TurnResult();
        foreach (var (part, _, _) in answers)
        {
            total.ProposedNodeIds.AddRange(part.Result.ProposedNodeIds);
            total.ProposalCount += part.Result.ProposalCount;
            total.OutdatedCount += part.Result.OutdatedCount;
        }

        await writer.AppendAsync(string.Join('\n', answers
            .Where(answer => answer.Text.Length > 0 && answer.part.Branch is not null)
            .Select(answer => $"- **{UntrustedText.OneLine(answer.part.Branch!.Label).Replace("*", null, StringComparison.Ordinal)}:** {answer.Text}")));
        return total;
    }

    /// <summary>People do not see what was refused, so they should know that something is missing.</summary>
    private async Task ReportOutdatedAsync(TurnResult result)
    {
        if (result.OutdatedCount > 0 && round.Work is null)
        {
            var what = result.OutdatedCount == 1 ? "1 suggestion" : $"{result.OutdatedCount} suggestions";
            var was = result.OutdatedCount == 1 ? "was" : "were";
            await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
                round.TenantId, round.MapId,
                $"{what} of the {turn.Agent.Name} {was} dropped, because the node is no longer on the map.",
                round.RunId, CancellationToken.None));
        }
    }

    private async Task<string?> PostAsync(
        MessageWriter writer, TurnResult result, CancellationToken cancellationToken)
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
                { HasUpdatedOutcome: true } => "I have updated the outcome.",
                { ProposalCount: > 0 } => "I have added some suggestions to the map.",
                _ => string.Empty,
            };
        }

        if (text.Length == 0)
        {
            // Most likely it has used up its tokens for thinking.
            LogNoAnswer(turn.Agent.Id, round.MapId);
            await writer.CancelAsync();
            await ReportFailureAsync();
            return null;
        }

        if (round.Work is { } work)
        {
            text = text.Length > ChatService.MaxContentLength ? text[..ChatService.MaxContentLength] : text;
            round.Spoken.Add(turn.Agent);
            await work.ReportAsync(new RunTurn(
                turn.Agent.Id, text, result.ProposalCount, round.CostOf(turn.Agent.Id)));
            return text;
        }

        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, turn.Agent.Actor,
            new NewAgentMessage(
                writer.MessageId, MessageKind.Message, text, round.RunId, writer.StartedAt, result.ProposedNodeIds,
                result.Questions.Count > 0 ? result.Questions : null, round.CostOf(turn.Agent.Id)),
            cancellationToken);
        if (posted.Value is not { } message)
        {
            // Switched off, or the map was deleted in the meantime.
            round.HasFailed = true;
            await writer.CancelAsync();
            return null;
        }

        await services.Notifier.MessagePostedAsync(message.Message);
        round.Spoken.Add(turn.Agent);
        return message.Message.Content;
    }

    /// <summary>In the chat, the others then stay silent too. During a run they go on.</summary>
    private async Task ReportFailureAsync()
    {
        if (round.Work is { } work)
        {
            await work.ReportAsync(
                new RunTurn(
                    turn.Agent.Id, $"The {turn.Agent.Name} could not finish its part.", parts.Sum(part => part.Result.ProposalCount),
                    round.CostOf(turn.Agent.Id)),
                hasFailed: true);
            return;
        }

        round.HasFailed = true;
        await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
            round.TenantId, round.MapId, $"The {turn.Agent.Name} could not answer. Please try again in a moment.",
            round.RunId, CancellationToken.None));
    }

    /// <summary>The last message before the agent answers: the map as it is now and what to do.</summary>
    /// <param name="branch">The part of the map to work on, when others do the rest at the same time.</param>
    private string DescribeTurn(MapState state, Node? branch)
    {
        var text = new StringBuilder("The map as it is now:\n")
            .Append(round.Untrusted.Wrap(MapOutline.OfMap(
                state, round.Aliases, services.Options.MaxMapTokens, acceptedOnly: turn.Agent.KeepsOutcome,
                withNoteStarts: true)))
            .Append('\n');
        if (turn.Agent.KeepsOutcome)
        {
            text.Append('\n').Append(DescribeOutcome(round, state, services.TimeProvider)).Append('\n');
        }

        foreach (var node in turn.FocusNodeIds.Select(state.FindActiveNode).OfType<Node>()
            .Where(node => node.Id != state.RootNodeId))
        {
            text.Append("\nThe conversation is about this branch:\n")
                .Append(round.Untrusted.Wrap(MapOutline.OfBranch(
                    state, node, round.Aliases, services.Options.MaxMapTokens / 4, FocusDepth)))
                .Append('\n');
        }

        text.Append("\nThe current phase is ").Append(state.Phase).Append(".\n");
        if (turn.Reason == TurnReason.NewMap)
        {
            text.Append("This map is new. Follow \"Starting a new map\".\n");
        }
        else if (turn is { Reason: TurnReason.DocumentDraft, Document: { } document })
        {
            text.Append("Somebody asked for a first draft from this document. ")
                .Append("Follow \"Making a first draft from a document\".\n")
                .Append(round.Untrusted.Wrap(
                    DocumentExcerpt.Write(document, parts[0].Result, services.Options.MaxDocumentTokens)))
                .Append('\n');
        }
        else if (turn.Reason == TurnReason.PhaseChanged)
        {
            text.Append("The group has just gone to this phase, and you have the lead in it. ")
                .Append("Nobody has asked you anything: do what your role is for, on the map as a whole.\n");
        }
        else if (turn.Reason == TurnReason.InternetSwitchedOn)
        {
            text.Append("The owner has just switched on the internet for this map, and you have the lead in this phase. ")
                .Append("Nobody has asked you anything: look for facts about the ideas that matter most to the goal.\n");
        }
        else if (turn is { Reason: TurnReason.SuggestionsReviewed, Task: { } review })
        {
            text.Append("People have just reviewed the last suggestions. Follow \"After a review\".\n")
                .Append(round.Untrusted.Wrap(review)).Append('\n');
        }
        else if (turn.Task is { Length: > 0 } task)
        {
            text.Append("What is needed from you now:\n").Append(round.Untrusted.Wrap(task)).Append('\n');
        }

        if (round.Work is { } work)
        {
            text.Append("The team works by itself for a few rounds, and people look at the result afterwards. ")
                .Append("Nobody is reading along, so don't ask anybody anything: what people have to answer goes on the map as a node of the type Question. ")
                .Append("What you write now goes in the report of this run and not in the chat: one or two sentences about what you suggested and why. ")
                .Append("You may build on suggestions that are not accepted yet.\n");
            if (work.FocusNodeId is { } focusId && state.FindActiveNode(focusId) is { } focus)
            {
                text.Append("Work only on this node and what is below it:\n")
                    .Append(round.Untrusted.Wrap(MapOutline.OfBranch(
                        state, focus, round.Aliases, services.Options.MaxMapTokens / 2, int.MaxValue)))
                    .Append('\n');
            }
        }

        if (round.Spoken.Count > 0)
        {
            var other = round.Spoken[^1].Name;
            text.Append("The ").Append(other).Append(" has just spoken; that is the last message you see. ")
                .Append("Don't give a separate answer next to it. React to it: say by name what you build on, ")
                .Append("or what you see differently and why. Don't repeat what is already said.\n");
        }

        if (branch is not null)
        {
            // The whole branch with its notes, so that new ideas build on what is in it already.
            text.Append("Work only below this node; this is what is in it now:\n")
                .Append(round.Untrusted.Wrap(MapOutline.OfBranch(
                    state, branch, round.Aliases, services.Options.MaxMapTokens / 4, int.MaxValue)))
                .Append("\nAt the same time, others are working below these nodes:\n")
                .Append(round.Untrusted.Wrap(string.Join('\n', parts.Select(part => part.Branch).OfType<Node>()
                    .Where(other => other.Id != branch.Id)
                    .Select(other => MapOutline.Line(other, round.Aliases, withBody: false)))))
                .Append("\nYou don't see what they suggest. So suggest only what fits below your node, at any level of it, ")
                .Append("and leave out what they could think of as well. In the chat, write one sentence of at most 20 words ")
                .Append("about the direction you took, without repeating the name of the node.\n");
        }

        if (turn.Agent.Tools.Contains(AgentToolbox.ProposeNodes))
        {
            var reach = round.Map.Settings.Reach;
            text.Append('\n').Append(PromptFiles.Read($"reach-{reach.ToString().ToLowerInvariant()}.md"))
                .Append("\nYou can make at most ").Append(services.Options.For(reach).ProposalsPerTurn)
                .Append(" suggestions in this turn, nodes below new nodes included.\n");
        }

        return text.Append("It is your turn, ").Append(turn.Agent.Name).Append('.').ToString();
    }

    /// <summary>The outcome so far, for the agent that writes it.</summary>
    internal static string DescribeOutcome(Round round, MapState state, TimeProvider timeProvider) =>
        $"""
        The outcome as it is now:
        {round.Untrusted.Wrap(OutcomeText.Write(state.Outcome, round.OutcomeAliases, round.Aliases))}
        Today is {timeProvider.GetUtcNow().ToString("dddd yyyy-MM-dd", CultureInfo.InvariantCulture)}.
        """;

    [LoggerMessage(LogLevel.Error, "Agent {Agent} failed on map {MapId}.")]
    private partial void LogFailed(Exception exception, string agent, string mapId);

    [LoggerMessage(LogLevel.Warning, "Agent {Agent} gave no answer on map {MapId}.")]
    private partial void LogNoAnswer(string agent, string mapId);
}

/// <summary>One model at work within a turn. A turn has several when an agent works on more branches at once.</summary>
internal sealed record TurnPart(AIAgent Agent, TurnResult Result, Node? Branch);
