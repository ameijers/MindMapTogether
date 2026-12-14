using Microsoft.Extensions.AI;

namespace MindMapTogether.Agents.Configuration;

/// <summary>One agent in the "Agents" section of the configuration. The key of the section is its id.</summary>
public sealed class AgentOptions
{
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>What the agent does, in a few words. People and the Facilitator see this.</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Name of a colour that the web app knows.</summary>
    public string Color { get; set; } = string.Empty;

    /// <summary>A file in the Prompts folder.</summary>
    public string PromptFile { get; set; } = string.Empty;

    /// <summary>Name of the Foundry deployment.</summary>
    public string Deployment { get; set; } = string.Empty;

    /// <summary>Limit for one model call, including what a reasoning model thinks.</summary>
    public int MaxOutputTokens { get; set; }

    public ReasoningEffort? ReasoningEffort { get; set; }

    /// <summary>Names of <see cref="Tools.AgentToolbox"/>.</summary>
    public IList<string> Tools { get; } = [];
}

/// <summary>The "AgentRuntime" section: limits for all agents together.</summary>
public sealed class AgentRuntimeOptions
{
    public const string Section = "AgentRuntime";

    /// <summary>Deployment for the question who should answer, which is asked for most messages.</summary>
    public string SpeakerChoiceDeployment { get; set; } = string.Empty;

    public int SpeakerChoiceMaxOutputTokens { get; set; } = 800;

    /// <summary>How long nobody must have said anything before agents react.</summary>
    public TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(1.2);

    /// <summary>Agents wait for people who are typing, but not forever.</summary>
    public TimeSpan MaxWaitForTyping { get; set; } = TimeSpan.FromSeconds(20);

    public TimeSpan MaxRoundTime { get; set; } = TimeSpan.FromMinutes(3);

    public int MaxParallelRounds { get; set; } = 4;

    public int MaxModelCallsPerTurn { get; set; } = 6;

    public int MaxProposalsPerTurn { get; set; } = 10;

    public int MaxHistoryMessages { get; set; } = 20;

    public int MaxHistoryTokens { get; set; } = 2_000;

    public int MaxMapTokens { get; set; } = 2_500;

    /// <summary>Time between two pieces of a message. Every piece counts towards the limits of SignalR.</summary>
    public TimeSpan StreamInterval { get; set; } = TimeSpan.FromMilliseconds(300);
}
