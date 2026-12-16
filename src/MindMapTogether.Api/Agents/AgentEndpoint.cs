using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Agents;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Agents;

/// <param name="Color">Name of a colour in the web app.</param>
/// <param name="Model">The model it uses unless the owner of a map chooses another.</param>
/// <param name="Thinking">The same for how much it thinks.</param>
/// <param name="Models">The models that can be chosen for it.</param>
public sealed record AgentResponse(
    string Id, string Name, string Role, string Color, string Model, ThinkingLevel Thinking, IReadOnlyList<string> Models);

internal static class AgentEndpoint
{
    /// <summary>The agents that people can work with; none when there are no models.</summary>
    public static void MapAgentEndpoint(this WebApplication app) =>
        app.MapGet("/api/agents", (AgentRegistry registry, IChatModelFactory models) =>
            (models.IsAvailable ? registry.All : [])
                .Select(agent => new AgentResponse(
                    agent.Id, agent.Name, agent.Role, agent.Color, agent.Deployment,
                    AgentRegistry.LevelOf(agent.ReasoningEffort), registry.Models)));
}
