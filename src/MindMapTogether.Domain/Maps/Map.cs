namespace MindMapTogether.Domain.Maps;

/// <summary>
/// Map metadata. <see cref="Phase"/> and <see cref="Version"/> are copies for listing maps;
/// <see cref="MapState"/> holds the authoritative values.
/// </summary>
public sealed record Map(
    string Id,
    string TenantId,
    string Title,
    string Goal,
    OutcomeType OutcomeType,
    Phase Phase,
    string OwnerId,
    IReadOnlyList<MapMember> Members,
    MapSettings Settings,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>The role of a person on this map; null when they do not take part in it.</summary>
    public MapRole? RoleOf(string userId) =>
        Members.FirstOrDefault(member => string.Equals(member.UserId, userId, StringComparison.Ordinal))?.Role;
}

public sealed record MapMember(string UserId, string DisplayName, MapRole Role);

/// <param name="Layout">How the map is laid out, for everybody on it.</param>
public sealed record MapSettings(
    decimal RunBudget,
    decimal MapBudget,
    bool WebResearchEnabled,
    AcceptancePolicy DefaultAcceptancePolicy,
    IReadOnlyList<string> EnabledAgents,
    MapLayout Layout = MapLayout.Balanced,
    bool SuggestRelations = true,
    AgentReach Reach = AgentReach.Thorough,
    string Brief = "",
    IReadOnlyList<AgentModelChoice>? AgentModels = null)
{
    /// <summary>The most a brief can have. Every agent reads all of it with every turn.</summary>
    public const int MaxBriefLength = 2_000;
}

/// <summary>
/// Another model or more thinking for one agent on one map, instead of what the configuration says.
/// The deployment must be one of the models that the agents use.
/// </summary>
public sealed record AgentModelChoice(string AgentId, string Deployment, ThinkingLevel Thinking);

/// <summary>How much a model thinks before it answers: more is better and slower, and costs more.</summary>
public enum ThinkingLevel { Low, Medium, High }

/// <summary>
/// How far the agents go on a map. Focused: a few suggestions on what is asked, one level deep.
/// Thorough: every main branch, two levels deep. Deep: every branch, three levels deep and more per
/// turn. The owner chooses; the budgets still apply.
/// </summary>
public enum AgentReach { Focused, Thorough, Deep }

/// <summary>
/// The shape of the map on the canvas. Balanced puts branches left and right of the central topic, Right
/// only to the right, Down from top to bottom like an organisation chart, and Radial in circles around it.
/// </summary>
public enum MapLayout { Balanced, Right, Down, Radial }
