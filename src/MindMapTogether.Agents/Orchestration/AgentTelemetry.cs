using System.Diagnostics;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Traces of the agents. They say who worked on which map, never what was said.</summary>
public static class AgentTelemetry
{
    public const string SourceName = "MindMapTogether.Agents";

    private static readonly ActivitySource Source = new(SourceName);

    /// <param name="agentName">Null for the round as a whole.</param>
    internal static Activity? Start(string name, Round round, Phase? phase, string? agentName = null) =>
        Source.StartActivity(name).Tag(round, phase, agentName);

    internal static Activity? Tag(this Activity? activity, Round round, Phase? phase, string? agentName) => activity?
        .SetTag("tenantId", round.TenantId)
        .SetTag("mapId", round.MapId)
        .SetTag("runId", round.RunId)
        .SetTag("phase", phase?.ToString())
        .SetTag("agentName", agentName);
}
