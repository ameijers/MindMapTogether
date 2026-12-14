using System.ComponentModel;
using Microsoft.Extensions.AI;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tools;

/// <summary>What the tools need from the rest of the application.</summary>
internal sealed record ToolServices(
    IMapRepository Maps,
    OperationEngine Engine,
    ChatService Chat,
    IMapNotifier Notifier,
    AgentRuntimeOptions Options,
    TimeProvider TimeProvider);

/// <summary>
/// The tools of one agent during one turn (README section 5.2). Changes go through the operation
/// engine with the agent as actor, so they become suggestions. The answers are texts for the model;
/// when something is not possible, the answer says why, so that it can try something else.
/// </summary>
internal sealed class AgentToolbox(ToolServices services, Round round, AgentDefinition agent, TurnResult result)
{
    private const int MaxSearchResults = 10;
    private const int MaxBranchDepth = 6;
    private const int MaxQuestions = 3;
    private const int MaxOptions = 4;
    private const int MaxQuestionLength = 300;
    private const int MaxOptionLength = 80;

    private static readonly Dictionary<string, Func<AgentToolbox, Delegate>> Tools = new(StringComparer.Ordinal)
    {
        ["get_map_summary"] = toolbox => toolbox.GetMapSummaryAsync,
        ["get_subtree"] = toolbox => toolbox.GetSubtreeAsync,
        ["search_nodes"] = toolbox => toolbox.SearchNodesAsync,
        ["propose_nodes"] = toolbox => toolbox.ProposeNodesAsync,
        ["propose_link"] = toolbox => toolbox.ProposeLinkAsync,
        ["raise_hand"] = toolbox => toolbox.RaiseHandAsync,
        ["ask_humans"] = toolbox => toolbox.AskHumans,
        ["set_phase"] = toolbox => toolbox.SetPhaseAsync,
    };

    public static IReadOnlyCollection<string> Names => Tools.Keys;

    /// <summary>Only the tools that the configuration gives to this agent.</summary>
    public IList<AITool> Create() =>
        [.. agent.Tools.Select(name => AIFunctionFactory.Create(Tools[name](this), name))];

    [Description("Gets an outline of the whole map as it is now.")]
    public async Task<string> GetMapSummaryAsync(CancellationToken cancellationToken) =>
        await FindStateAsync(cancellationToken) is { } state
            ? round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, services.Options.MaxMapTokens))
            : MapIsGone;

    [Description("Gets one branch of the map with the explanation of every node.")]
    public async Task<string> GetSubtreeAsync(
        [Description("Node at the top of the branch, such as n12.")] string nodeId,
        [Description("How many levels below it, 1 to 6.")] int depth,
        CancellationToken cancellationToken)
    {
        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        return FindNode(state, nodeId) is { } node
            ? round.Untrusted.Wrap(MapOutline.OfBranch(
                state, node, round.Aliases, services.Options.MaxMapTokens, Math.Clamp(depth, 1, MaxBranchDepth)))
            : NoSuchNode(nodeId);
    }

    [Description("Finds nodes by words in their label or explanation. Use it to prevent duplicates.")]
    public async Task<string> SearchNodesAsync(
        [Description("One or more words.")] string query, CancellationToken cancellationToken)
    {
        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var found = state.Nodes.Values
            .Where(node => node.IsActive())
            .Select(node => (Node: node, Hits: words.Count(word => Contains(node.Label, word) || Contains(node.Body, word))))
            .Where(item => item.Hits > 0)
            .OrderByDescending(item => item.Hits).ThenBy(item => item.Node.Id, StringComparer.Ordinal)
            .Take(MaxSearchResults)
            .Select(item => MapOutline.Line(item.Node, round.Aliases, withBody: true))
            .ToList();
        return found.Count > 0 ? round.Untrusted.Wrap(string.Join('\n', found)) : "Nothing found.";
    }

    /// <summary>Several at once: a small model rarely calls a tool more than once at the same time.</summary>
    [Description("Suggests new nodes. People accept or reject them. Put all your suggestions in one call.")]
    public async Task<string> ProposeNodesAsync(
        [Description("The nodes, in the order in which they should appear.")] IReadOnlyList<NodeInput> nodes,
        CancellationToken cancellationToken)
    {
        var answers = new List<string>();
        foreach (var node in nodes)
        {
            answers.Add(await ProposeNodeAsync(node, cancellationToken));
        }

        return answers.Count > 0 ? string.Join('\n', answers) : "There was no node.";
    }

    private async Task<string> ProposeNodeAsync(NodeInput input, CancellationToken cancellationToken)
    {
        var (parentId, label, type, body) = input;
        if (RefuseProposal() is { } refusal)
        {
            return refusal;
        }

        if (type == NodeType.Evidence)
        {
            return "Evidence needs a source, and you have none. Nothing was suggested.";
        }

        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        if (FindNode(state, parentId) is not { } parent)
        {
            return NoSuchNode(parentId);
        }

        var same = UntrustedText.OneLine(label);
        if (state.Nodes.Values.FirstOrDefault(node => node.IsActive()
            && string.Equals(UntrustedText.OneLine(node.Label), same, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            return $"This is already on the map as {round.Aliases.Of(existing.Id)}. Nothing was suggested.";
        }

        var nodeId = NewId();
        var problem = await SubmitAsync(
            state,
            new AddNodePayload(nodeId, parent.Id, same, type, string.IsNullOrWhiteSpace(body) ? null : body.Trim()),
            cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        result.ProposedNodeIds.Add(nodeId);
        return $"Suggested as {round.Aliases.Of(nodeId)}.";
    }

    [Description("Suggests a cross-link between two nodes that are not parent and child. People accept or reject it.")]
    public async Task<string> ProposeLinkAsync(
        [Description("Node where the link starts, such as n12.")] string fromId,
        [Description("Node where the link ends.")] string toId,
        [Description("Read it as: from, relation, to.")] RelationType relation,
        CancellationToken cancellationToken)
    {
        if (RefuseProposal() is { } refusal)
        {
            return refusal;
        }

        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        if (FindNode(state, fromId) is not { } from)
        {
            return NoSuchNode(fromId);
        }

        return FindNode(state, toId) is { } to
            ? await SubmitAsync(state, new AddEdgePayload(NewId(), from.Id, to.Id, relation), cancellationToken)
                ?? "Suggested."
            : NoSuchNode(toId);
    }

    [Description("Suggests to go to another phase. People confirm it.")]
    public async Task<string> SetPhaseAsync(
        [Description("The phase to go to.")] Phase phase, CancellationToken cancellationToken)
    {
        if (await FindStateAsync(cancellationToken) is not { } state)
        {
            return MapIsGone;
        }

        if (state.Phase == phase)
        {
            return $"The map is already in the phase {phase}.";
        }

        return state.ProposedChanges.Values.Any(change =>
            change.Status == SuggestionStatus.Proposed && change.Payload is SetPhasePayload)
            ? "A change of phase has already been suggested. People have not decided yet."
            : await SubmitAsync(state, new SetPhasePayload(phase), cancellationToken) ?? "Suggested.";
    }

    [Description("Lets the group know that you have something to add, without interrupting. Only when you have no full answer to give.")]
    public async Task<string> RaiseHandAsync(
        [Description("What you would like to say, in one or two sentences.")] string summary,
        CancellationToken cancellationToken)
    {
        if (result.HasRaisedHand)
        {
            return "Your hand is already up.";
        }

        var now = services.TimeProvider.GetUtcNow();
        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, agent.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.HandRaise, summary, round.RunId, now),
            cancellationToken);
        if (posted.Value is not { } message)
        {
            return posted.Error!;
        }

        result.HasRaisedHand = true;
        await services.Notifier.MessagePostedAsync(message.Message);
        return "Your hand is up. Write nothing else.";
    }

    [Description("Asks the people one to three questions. They appear below your chat message. Call this once.")]
    public string AskHumans(
        [Description("The questions, the most important one first.")] IReadOnlyList<QuestionInput> questions)
    {
        var valid = questions
            .Where(question => !string.IsNullOrWhiteSpace(question.Question))
            .Take(MaxQuestions)
            .Select(question => new HumanQuestion(
                Cut(question.Question, MaxQuestionLength),
                [.. (question.Options ?? [])
                    .Where(option => !string.IsNullOrWhiteSpace(option))
                    .Select(option => Cut(option, MaxOptionLength))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(MaxOptions)]))
            .ToList();
        if (valid.Count == 0)
        {
            return "There was no question.";
        }

        result.Questions = valid;
        return "The questions will appear below your message. Don't repeat them in your text.";
    }

    /// <summary>Returns null when the suggestion was saved, and otherwise an explanation for the model.</summary>
    private async Task<string?> SubmitAsync(
        MapState state, OperationPayload payload, CancellationToken cancellationToken)
    {
        var submitted = await services.Engine.SubmitAsync(
            new OperationIntent(
                round.TenantId, round.MapId, agent.Actor, ClientOpId: null, state.Version, payload, round.RunId),
            cancellationToken);
        if (submitted is SubmitResult.Rejected rejected)
        {
            return $"Not possible: {rejected.Rejection.Message}";
        }

        result.ProposalCount++;
        await services.Notifier.OperationAppliedAsync(((SubmitResult.Applied)submitted).Operation);
        return null;
    }

    private string? RefuseProposal() =>
        result.ProposalCount >= services.Options.MaxProposalsPerTurn
            ? "You have suggested enough for one turn. Let people look at it first."
            : null;

    private Task<MapState?> FindStateAsync(CancellationToken cancellationToken) =>
        services.Maps.GetStateAsync(round.TenantId, round.MapId, cancellationToken);

    private Node? FindNode(MapState state, string alias) =>
        round.Aliases.Find(alias) is { } id ? state.FindActiveNode(id) : null;

    private string NewId() => Guid.CreateVersion7(services.TimeProvider.GetUtcNow()).ToString();

    private static bool Contains(string? text, string word) =>
        text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    private static string Cut(string text, int length)
    {
        var line = UntrustedText.OneLine(text);
        return line.Length <= length ? line : line[..length];
    }

    private const string MapIsGone = "The map does not exist any more. Stop.";

    private static string NoSuchNode(string alias) => $"There is no node {alias}. It may have been deleted.";
}

/// <summary>A new node as the model writes it.</summary>
internal sealed record NodeInput(
    [property: Description("Node to put it under, such as n12.")] string ParentId,
    [property: Description("Two to six words.")] string Label,
    [property: Description("The kind of node.")] NodeType Type,
    [property: Description("One or two sentences of explanation, when the label needs it.")] string? Body = null);

/// <summary>A question as the model writes it.</summary>
internal sealed record QuestionInput(
    [property: Description("One short question.")] string Question,
    [property: Description("Two to four short answers to choose from; empty for an open question.")]
    IReadOnlyList<string>? Options = null);
