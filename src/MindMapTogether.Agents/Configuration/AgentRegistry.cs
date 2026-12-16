using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Configuration;

/// <param name="Instructions">The complete system prompt: the rules for everybody and those of this agent.</param>
public sealed record AgentDefinition(
    string Id,
    string Name,
    string Role,
    string Color,
    string Deployment,
    int MaxOutputTokens,
    ReasoningEffort? ReasoningEffort,
    IReadOnlyList<string> Tools,
    string Instructions,
    Phase? LeadsPhase = null,
    bool WorksOnBranches = false)
{
    /// <summary>The Builder, whatever it is called.</summary>
    public bool KeepsOutcome => Tools.Contains(AgentToolbox.UpdateOutcome);

    /// <summary>The Researcher, whatever it is called.</summary>
    public bool NeedsSources => Tools.Contains(AgentToolbox.SearchDocuments);

    public Actor Actor { get; } = new(ActorKind.Agent, Id, Name);
}

/// <summary>All agents that exist, from the configuration. A mistake in it stops the app from starting.</summary>
public sealed class AgentRegistry
{
    public const string Section = "Agents";

    /// <summary>The agent that leads the conversation and starts new maps.</summary>
    public const string FacilitatorId = "facilitator";

    private AgentRegistry(IReadOnlyList<AgentDefinition> agents)
    {
        All = agents;
        Models = [.. agents.Select(agent => agent.Deployment).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>The Facilitator first, then by name, as the configuration has them.</summary>
    public IReadOnlyList<AgentDefinition> All { get; }

    /// <summary>The models that the agents use, and that an owner can choose from for an agent on a map.</summary>
    public IReadOnlyList<string> Models { get; }

    public static AgentRegistry Load(IConfiguration configuration)
    {
        var agents = configuration.GetSection(Section).GetChildren().Select(Read)
            .OrderBy(agent => agent.Id != FacilitatorId)
            .ThenBy(agent => agent.Name, StringComparer.Ordinal)
            .ToList();
        return agents.Any(agent => agent.Id == FacilitatorId)
            ? new AgentRegistry(agents)
            : throw new InvalidOperationException($"{Section}:Facilitator is required.");
    }

    /// <summary>The agents that are switched on for a map, with the models and thinking that its owner chose.</summary>
    public IReadOnlyList<AgentDefinition> EnabledOn(Map map) =>
        [.. All.Where(agent => map.Settings.EnabledAgents.Contains(agent.Id, StringComparer.OrdinalIgnoreCase))
            .Select(agent => WithChoice(agent, map.Settings.AgentModels))];

    /// <summary>Why these choices can't be used, or null when they can.</summary>
    public string? Check(IReadOnlyList<AgentModelChoice> choices) =>
        choices.FirstOrDefault(choice => !All.Any(agent => agent.Id.Equals(choice.AgentId, StringComparison.OrdinalIgnoreCase)))
            is { } agent ? $"There is no agent '{agent.AgentId}'."
        : choices.FirstOrDefault(choice => !Models.Contains(choice.Deployment)) is { } model
            ? $"There is no model '{model.Deployment}'." : null;

    /// <summary>
    /// The agent with the model and thinking chosen for the map. More thinking gets more room for output,
    /// because the model's thoughts count as output too.
    /// </summary>
    public static AgentDefinition WithChoice(AgentDefinition agent, IReadOnlyList<AgentModelChoice>? choices)
    {
        if (choices?.FirstOrDefault(choice => choice.AgentId.Equals(agent.Id, StringComparison.OrdinalIgnoreCase))
            is not { } choice)
        {
            return agent;
        }

        var effort = EffortOf(choice.Thinking);
        return agent with
        {
            Deployment = choice.Deployment,
            ReasoningEffort = effort,
            MaxOutputTokens = agent.MaxOutputTokens * RoomFor(effort) / RoomFor(agent.ReasoningEffort ?? ReasoningEffort.Low),
        };
    }

    /// <summary>The thinking level of an agent as people choose it.</summary>
    public static ThinkingLevel LevelOf(ReasoningEffort? effort) =>
        effort == ReasoningEffort.High ? ThinkingLevel.High
        : effort == ReasoningEffort.Medium ? ThinkingLevel.Medium
        : ThinkingLevel.Low;

    private static ReasoningEffort EffortOf(ThinkingLevel level) => level switch
    {
        ThinkingLevel.High => ReasoningEffort.High,
        ThinkingLevel.Medium => ReasoningEffort.Medium,
        _ => ReasoningEffort.Low,
    };

    private static int RoomFor(ReasoningEffort effort) =>
        effort == ReasoningEffort.High ? 4 : effort == ReasoningEffort.Medium ? 2 : 1;

    private static AgentDefinition Read(IConfigurationSection section)
    {
        var options = section.Get<AgentOptions>() ?? new AgentOptions();
        Require(section, nameof(options.DisplayName), options.DisplayName);
        Require(section, nameof(options.Role), options.Role);
        Require(section, nameof(options.Color), options.Color);
        Require(section, nameof(options.PromptFile), options.PromptFile);
        Require(section, nameof(options.Deployment), options.Deployment);

        if (options.MaxOutputTokens <= 0)
        {
            throw new InvalidOperationException($"{section.Path}:{nameof(options.MaxOutputTokens)} must be positive.");
        }

        if (options.Tools.FirstOrDefault(tool => !AgentToolbox.Names.Contains(tool)) is { } unknown)
        {
            throw new InvalidOperationException($"{section.Path}:{nameof(options.Tools)}: '{unknown}' does not exist.");
        }

        return new AgentDefinition(
            section.Key.ToLowerInvariant(), options.DisplayName, options.Role, options.Color, options.Deployment,
            options.MaxOutputTokens, options.ReasoningEffort, [.. options.Tools],
            $"{PromptFiles.Read("shared.md")}\n\n{PromptFiles.Read(options.PromptFile)}", options.LeadsPhase,
            options.WorksOnBranches);
    }

    private static void Require(IConfigurationSection section, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{section.Path}:{name} is required.");
        }
    }
}
