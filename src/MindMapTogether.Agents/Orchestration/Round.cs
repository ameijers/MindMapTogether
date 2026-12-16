using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// What belongs to one round: the agents' reaction to a new map, to what people just said or to a
/// change of the map, or one step of a run. Tools get the tenant and the map from here, so a model has
/// no way to reach anything else.
/// </summary>
/// <param name="work">For a round of "Let the team work"; null when agents react to people.</param>
internal sealed class Round(string runId, string userId, Map map, TeamWork? work = null) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, decimal> _costs = new(StringComparer.Ordinal);

    public string RunId { get; } = runId;

    /// <summary>The person whose message or change the agents react to.</summary>
    public string UserId { get; } = userId;

    public Map Map { get; } = map;

    /// <summary>The brief of the map, also after the Facilitator added to it during this round.</summary>
    public string Brief { get; set; } = map.Settings.Brief;

    public TeamWork? Work { get; } = work;

    /// <summary>Set when an agent wanted to go on, but a budget did not allow it.</summary>
    public BudgetKind? UsedUp { get; set; }

    /// <summary>What this round has cost until now.</summary>
    public decimal Cost
    {
        get
        {
            lock (_lock)
            {
                return _costs.Values.Sum();
            }
        }
    }

    public bool IsRunBudgetUsedUp => Work is { } team && team.SpentBefore + Cost >= team.Budget;

    public decimal CostOf(string agentId)
    {
        lock (_lock)
        {
            return _costs.GetValueOrDefault(agentId);
        }
    }

    /// <summary>Agents can work at the same time.</summary>
    public void AddCost(string agentId, decimal cost)
    {
        lock (_lock)
        {
            _costs[agentId] = _costs.GetValueOrDefault(agentId) + cost;
        }
    }

    public string TenantId => Map.TenantId;

    public string MapId => Map.Id;

    public NodeAliases Aliases { get; } = new();

    /// <summary>Short ids for the items of the outcome.</summary>
    public NodeAliases OutcomeAliases { get; } = new("o");

    public UntrustedText Untrusted { get; } = new();

    /// <summary>
    /// One suggestion at a time. Otherwise two agents that work at the same time could both find that
    /// something is not on the map yet, and both suggest it.
    /// </summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>Set when an agent could not answer. The others then stay silent too.</summary>
    public bool HasFailed { get; set; }

    /// <summary>Who has said something in this round, in order.</summary>
    public List<AgentDefinition> Spoken { get; } = [];

    private int _webSearches;

    /// <summary>How many of these searches are still allowed in this round. They then count as done.</summary>
    public int TakeWebSearches(int wanted, int max)
    {
        // Agents can work at the same time.
        var before = Interlocked.Add(ref _webSearches, wanted) - wanted;
        return Math.Clamp(max - before, 0, wanted);
    }

    public void Dispose() => Gate.Dispose();
}

/// <summary>Why an agent gets the floor.</summary>
internal enum TurnReason
{
    Message, NewMap, PhaseChanged, DocumentDraft, InternetSwitchedOn, SuggestionsReviewed,

    /// <summary>The team works by itself.</summary>
    TeamWork,
}

/// <summary>One agent that gets the floor in a round.</summary>
/// <param name="Task">
/// What the Facilitator asks for, or what people did with the suggestions; null when somebody addressed
/// the agent directly.
/// </param>
/// <param name="FocusNodeIds">Nodes the conversation is about.</param>
/// <param name="BranchIds">
/// Branches to work on at the same time, with one model call each. Empty for a normal turn.
/// </param>
/// <param name="Document">The document to make a first draft from; null for all other reasons.</param>
internal sealed record SpeakerTurn(
    AgentDefinition Agent,
    string? Task,
    TurnReason Reason,
    IReadOnlyList<string> FocusNodeIds,
    IReadOnlyList<string> BranchIds,
    LibraryDocument? Document = null);

/// <summary>What an agent has done in its turn, besides writing.</summary>
internal sealed class TurnResult
{
    public List<string> ProposedNodeIds { get; } = [];

    public int ProposalCount { get; set; }

    /// <summary>Suggestions about something that people removed while the agent was working.</summary>
    public int OutdatedCount { get; set; }

    public IReadOnlyList<HumanQuestion> Questions { get; set; } = [];

    public bool HasRaisedHand { get; set; }

    /// <summary>The Facilitator adds to the brief at most once per turn.</summary>
    public bool HasAddedToBrief { get; set; }

    public bool HasUpdatedOutcome { get; set; }

    /// <summary>What the model found in documents and on the internet in this turn, by the short id that it knows.</summary>
    public Dictionary<string, SourceRef> Passages { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes a passage usable as a source, and returns it as the model gets to see it.</summary>
    public string AddPassage(KnowledgePassage passage, int maxLength)
    {
        var id = $"s{Passages.Count + 1}";
        Passages.Add(id, passage.Source);
        var place = passage.Source.Location is { } location ? $", {UntrustedText.OneLine(location)}" : null;
        return $"{id} ({UntrustedText.OneLine(passage.Source.Title)}{place}): {UntrustedText.Cut(passage.Text, maxLength)}";
    }
}
