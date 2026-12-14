using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Agents;

namespace MindMapTogether.Api.Agents;

/// <param name="Color">Name of a colour in the web app.</param>
public sealed record AgentResponse(string Id, string Name, string Role, string Color);

internal static class AgentEndpoint
{
    /// <summary>The agents that people can work with; none when there are no models.</summary>
    public static void MapAgentEndpoint(this WebApplication app) =>
        app.MapGet("/api/agents", (AgentRegistry registry, IChatModelFactory models) =>
            (models.IsAvailable ? registry.All : [])
                .Select(agent => new AgentResponse(agent.Id, agent.Name, agent.Role, agent.Color)));
}
