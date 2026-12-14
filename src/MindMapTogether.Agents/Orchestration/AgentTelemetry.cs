using System.Diagnostics;
using MindMapTogether.Agents.Configuration;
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

    /// <summary>
    /// For an agent that works without the Agent Framework, which normally makes this span. Foundry
    /// finds the traces of an agent by these names.
    /// </summary>
    internal static Activity? StartAgent(AgentDefinition agent, Round round, Phase phase) =>
        Start($"invoke_agent {agent.Name}({agent.Id})", round, phase, agent.Id)?
            .SetTag("gen_ai.operation.name", "invoke_agent")
            .SetTag("gen_ai.agent.id", agent.Id)
            .SetTag("gen_ai.agent.name", agent.Name);

    internal static Activity? Tag(this Activity? activity, Round round, Phase? phase, string? agentName) => activity?
        .SetTag("tenantId", round.TenantId)
        .SetTag("mapId", round.MapId)
        .SetTag("runId", round.RunId)
        .SetTag("phase", phase?.ToString())
        .SetTag("agentName", agentName);
}
