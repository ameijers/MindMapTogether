using Microsoft.Extensions.AI;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tools;

/// <summary>What the tools need from the rest of the application.</summary>
internal sealed record ToolServices(
    IMapRepository Maps,
    DocumentLibrary Library,
    OperationEngine Engine,
    ChatService Chat,
    IMapNotifier Notifier,
    WebSearcher Web,
    ICostService Costs,
    AgentRuntimeOptions Options,
    TimeProvider TimeProvider)
{
    /// <summary>The owner has allowed it, and there is something to search with.</summary>
    public bool CanSearchWeb(Map map) => map.Settings.WebResearchEnabled && Web.IsAvailable;
}

/// <summary>
/// The tools of one agent during one turn (README section 5.2). Changes go through the operation
/// engine with the agent as actor, so they become suggestions. The answers are texts for the model;
/// when something is not possible, the answer says why, so that it can try something else. Tools take
/// lists, because a small model rarely calls a tool more than once at the same time.
/// </summary>
internal sealed partial class AgentToolbox(
    ToolServices services, Round round, AgentDefinition agent, TurnResult result)
{
    public const string ProposeNodes = "propose_nodes";
    public const string AskPeople = "ask_humans";
    public const string AddToBrief = "add_to_brief";
    public const string RaiseHand = "raise_hand";
    public const string SearchDocuments = "search_documents";
    public const string SearchWeb = "search_web";
    public const string SetPhase = "set_phase";
    public const string UpdateOutcome = "update_outcome";

    /// <summary>Tools that only make sense when somebody is there to react.</summary>
    public static IReadOnlyCollection<string> ForPeople { get; } = [AskPeople, RaiseHand, SetPhase, AddToBrief];

    private const string MapIsGone = "The map does not exist any more. Stop.";

    private static readonly Dictionary<string, Func<AgentToolbox, Delegate>> Tools = new(StringComparer.Ordinal)
    {
        ["get_map_summary"] = toolbox => toolbox.GetMapSummaryAsync,
        ["get_subtree"] = toolbox => toolbox.GetSubtreeAsync,
        ["search_nodes"] = toolbox => toolbox.SearchNodesAsync,
        [ProposeNodes] = toolbox => toolbox.ProposeNodesAsync,
        ["propose_update"] = toolbox => toolbox.ProposeUpdateAsync,
        ["propose_move"] = toolbox => toolbox.ProposeMoveAsync,
        ["propose_merge"] = toolbox => toolbox.ProposeMergeAsync,
        ["propose_link"] = toolbox => toolbox.ProposeLinkAsync,
        ["set_priority"] = toolbox => toolbox.SetPriorityAsync,
        [SearchDocuments] = toolbox => toolbox.SearchDocumentsAsync,
        [SearchWeb] = toolbox => toolbox.SearchWebAsync,
        [RaiseHand] = toolbox => toolbox.RaiseHandAsync,
        [AskPeople] = toolbox => toolbox.AskHumans,
        [AddToBrief] = toolbox => toolbox.AddToBriefAsync,
        [SetPhase] = toolbox => toolbox.SetPhaseAsync,
        [UpdateOutcome] = toolbox => toolbox.UpdateOutcomeAsync,
    };

    public static IReadOnlyCollection<string> Names => Tools.Keys;

    /// <summary>
    /// Only the tools that the configuration gives to this agent, and the internet only when the owner
    /// of the map has allowed it.
    /// </summary>
    /// <param name="isUseful">Leaves out what does not belong in this turn.</param>
    public IList<AITool> Create(Func<string, bool>? isUseful = null) =>
        [.. agent.Tools
            .Where(name => (isUseful is null || isUseful(name))
                && (name != SearchWeb || services.CanSearchWeb(round.Map)))
            .Select(name => AIFunctionFactory.Create(Tools[name](this), name))];

    /// <summary>Handles the items of a list one by one, so that one mistake does not spoil the rest.</summary>
    private async Task<string> ForEachAsync<T>(
        IReadOnlyList<T> items, Func<MapState, T, Task<string>> suggest, CancellationToken cancellationToken)
    {
        var answers = new List<string>();
        foreach (var item in items)
        {
            answers.Add(await SuggestAsync(state => suggest(state, item), cancellationToken));
        }

        return answers.Count > 0 ? string.Join('\n', answers) : "The list was empty.";
    }

    /// <summary>One suggestion, based on the map as it is at that moment.</summary>
    private async Task<string> SuggestAsync(
        Func<MapState, Task<string>> suggest, CancellationToken cancellationToken)
    {
        if (result.ProposalCount >= services.Options.For(round.Map.Settings.Reach).ProposalsPerTurn)
        {
            return "You have suggested enough for one turn. Let people look at it first.";
        }

        await round.Gate.WaitAsync(cancellationToken);
        try
        {
            if (round.Work is { IsFull: true })
            {
                return "The team has suggested enough in this run. Let people look at it first.";
            }

            return await FindStateAsync(cancellationToken) is { } state ? await suggest(state) : MapIsGone;
        }
        finally
        {
            round.Gate.Release();
        }
    }

    private async Task<string?> ProposeAsync(
        MapState state, OperationPayload payload, CancellationToken cancellationToken)
    {
        if (round.Work?.Allows(state, payload) == false)
        {
            return "Nothing was suggested, because this is outside the branch that the team works on.";
        }

        var problem = await SubmitAsync(state, payload, cancellationToken);
        if (problem is null)
        {
            result.ProposalCount++;
        }

        return problem;
    }

    /// <summary>Returns null when the operation was saved, and otherwise an explanation for the model.</summary>
    private async Task<string?> SubmitAsync(
        MapState state, OperationPayload payload, CancellationToken cancellationToken)
    {
        var submitted = await services.Engine.SubmitAsync(
            new OperationIntent(
                round.TenantId, round.MapId, agent.Actor, ClientOpId: null, state.Version, payload, round.RunId),
            cancellationToken);
        if (submitted is SubmitResult.Rejected { Rejection: var rejection })
        {
            if (rejection.Reason != RejectionReason.NodeNotFound)
            {
                return $"Not possible: {rejection.Message}";
            }

            // People removed it after we looked at the map.
            result.OutdatedCount++;
            return "This is no longer on the map, because somebody has just removed it.";
        }

        var applied = ((SubmitResult.Applied)submitted).Operation;
        round.Work?.Count(applied.Operation);
        await services.Notifier.OperationAppliedAsync(applied);
        return null;
    }

    private Task<MapState?> FindStateAsync(CancellationToken cancellationToken) =>
        services.Maps.GetStateAsync(round.TenantId, round.MapId, cancellationToken);

    private Node? FindNode(MapState state, string alias) =>
        round.Aliases.Find(alias) is { } id ? state.FindActiveNode(id) : null;

    /// <summary>For a suggestion about a node that is not there.</summary>
    private string MissingNode(string alias)
    {
        if (round.Aliases.Find(alias) is null)
        {
            return NoSuchNode(alias);
        }

        result.OutdatedCount++;
        return $"{alias} is no longer on the map, because somebody has just removed it.";
    }

    private static string NoSuchNode(string alias) => $"There is no node {alias}. It may have been deleted.";

    private string NewId() => Guid.CreateVersion7(services.TimeProvider.GetUtcNow()).ToString();

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
