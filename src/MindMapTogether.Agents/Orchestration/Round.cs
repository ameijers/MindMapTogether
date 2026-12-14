using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// What belongs to one round: the agents' reaction to a new map or to what people just said. Tools
/// get the tenant and the map from here, so a model has no way to reach anything else.
/// </summary>
internal sealed class Round(string runId, string userId, Map map)
{
    public string RunId { get; } = runId;

    /// <summary>The person whose message or map the agents react to.</summary>
    public string UserId { get; } = userId;

    public Map Map { get; } = map;

    public string TenantId => Map.TenantId;

    public string MapId => Map.Id;

    public NodeAliases Aliases { get; } = new();

    public UntrustedText Untrusted { get; } = new();

    /// <summary>Set when an agent could not answer. The others then stay silent too.</summary>
    public bool HasFailed { get; set; }
}

/// <summary>One agent that gets the floor in a round.</summary>
/// <param name="Task">What the Facilitator asks for; null when somebody addressed the agent directly.</param>
/// <param name="FocusNodeIds">Nodes the conversation is about.</param>
internal sealed record SpeakerTurn(
    AgentDefinition Agent, string? Task, bool IsNewMap, IReadOnlyList<string> FocusNodeIds);

/// <summary>What an agent has done in its turn, besides writing.</summary>
internal sealed class TurnResult
{
    public List<string> ProposedNodeIds { get; } = [];

    public int ProposalCount { get; set; }

    public IReadOnlyList<HumanQuestion> Questions { get; set; } = [];

    public bool HasRaisedHand { get; set; }
}
