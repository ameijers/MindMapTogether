using Microsoft.Extensions.AI;
using MindMapTogether.Domain.Maps;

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

    /// <summary>The phase in which this agent has the lead, if any.</summary>
    public Phase? LeadsPhase { get; set; }

    /// <summary>
    /// When it has the lead, it can work on several branches at the same time, one copy per branch:
    /// for ideas, facts or risks everywhere on the map.
    /// </summary>
    public bool WorksOnBranches { get; set; }

    /// <summary>Names of <see cref="Tools.AgentToolbox"/>.</summary>
    public IList<string> Tools { get; } = [];
}

/// <summary>The "AgentRuntime" section: limits for all agents together.</summary>
public sealed class AgentRuntimeOptions
{
    public const string Section = "AgentRuntime";

    /// <summary>
    /// Deployment for small jobs that happen often: choosing who answers, recaps, and keeping the
    /// outcome up to date in the background.
    /// </summary>
    public string LightDeployment { get; set; } = string.Empty;

    public int SpeakerChoiceMaxOutputTokens { get; set; } = 800;

    /// <summary>For suggesting what a new link means, with the light deployment.</summary>
    public int RelationSuggestionMaxOutputTokens { get; set; } = 800;

    /// <summary>The person is waiting in the dialog: after this they choose without help.</summary>
    public TimeSpan RelationSuggestionTime { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How long nobody must have said anything before agents react.</summary>
    public TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(1.2);

    /// <summary>Agents wait for people who are typing, but not forever.</summary>
    public TimeSpan MaxWaitForTyping { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>The pause after a change of phase, because people often click through several phases.</summary>
    public TimeSpan PhasePause { get; set; } = TimeSpan.FromSeconds(3);

    public TimeSpan MaxRoundTime { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Rounds in one run of "Let the team work".</summary>
    public int MaxRunRounds { get; set; } = 5;

    /// <summary>Agents that work in one round of a run.</summary>
    public int MaxAgentsPerRunRound { get; set; } = 3;

    /// <summary>The limits for each choice of how far the agents go on a map.</summary>
    public ReachOptions Focused { get; set; } = new()
    {
        ProposalsPerTurn = 10,
        SuggestionsPerRun = 30,
        ParallelBranches = 3,
        Levels = 1,
        OutputFactor = 1,
    };

    public ReachOptions Thorough { get; set; } = new()
    {
        ProposalsPerTurn = 15,
        SuggestionsPerRun = 60,
        ParallelBranches = 6,
        Levels = 2,
        OutputFactor = 2,
    };

    public ReachOptions Deep { get; set; } = new()
    {
        ProposalsPerTurn = 25,
        SuggestionsPerRun = 100,
        ParallelBranches = 8,
        Levels = 3,
        OutputFactor = 3,
    };

    public ReachOptions For(AgentReach reach) => reach switch
    {
        AgentReach.Focused => Focused,
        AgentReach.Deep => Deep,
        _ => Thorough,
    };

    public int RunPlanMaxOutputTokens { get; set; } = 1_500;

    public int CheckpointMaxOutputTokens { get; set; } = 1_000;

    public int MaxParallelRounds { get; set; } = 4;

    public int MaxModelCallsPerTurn { get; set; } = 6;

    public int MaxHistoryMessages { get; set; } = 20;

    public int MaxHistoryTokens { get; set; } = 2_000;

    /// <summary>
    /// How much of the map an agent sees: the whole tree up to a few hundred nodes, with the start of
    /// the notes when they fit too. Bigger maps lose their deepest levels first.
    /// </summary>
    public int MaxMapTokens { get; set; } = 6_000;

    /// <summary>How much of a document the Facilitator gets to see for a first draft.</summary>
    public int MaxDocumentTokens { get; set; } = 6_000;

    /// <summary>
    /// The pause after somebody has accepted or rejected a suggestion. The Facilitator only reacts
    /// when all of them have been reviewed.
    /// </summary>
    public TimeSpan ReviewPause { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Whether maps can use the internet at all. Off when the web search of Foundry is blocked in the
    /// subscription, or when no question may leave the region.
    /// </summary>
    public bool AllowWebSearch { get; set; } = true;

    /// <summary>Questions to the internet in one round, for all agents together. Each of them costs money.</summary>
    public int MaxWebSearchesPerRound { get; set; } = 4;

    public TimeSpan MaxWebSearchTime { get; set; } = TimeSpan.FromSeconds(45);

    public int WebSearchMaxOutputTokens { get; set; } = 1_500;

    /// <summary>Messages after which the Facilitator sums up the conversation.</summary>
    public int RecapAfterMessages { get; set; } = 10;

    /// <summary>The same for somebody who comes back: messages that this person has not seen.</summary>
    public int RecapAfterMissedMessages { get; set; } = 5;

    public int RecapMaxOutputTokens { get; set; } = 1_000;

    public OutcomeKeeperOptions Outcome { get; set; } = new();

    /// <summary>Time between two pieces of a message. Every piece counts towards the limits of SignalR.</summary>
    public TimeSpan StreamInterval { get; set; } = TimeSpan.FromMilliseconds(300);
}

/// <summary>When the outcome is updated in the background, after changes on the map.</summary>
public sealed class OutcomeKeeperOptions
{
    /// <summary>How long nothing must have changed.</summary>
    public TimeSpan Pause { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The same in the phase in which the outcome is written.</summary>
    public TimeSpan PauseInLeadPhase { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>When people keep changing the map.</summary>
    public TimeSpan MaxWait { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Time between two updates of the same map.</summary>
    public TimeSpan MinInterval { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>A map with less on it has no outcome worth writing.</summary>
    public int MinNodes { get; set; } = 5;

    public int MaxOutputTokens { get; set; } = 3_000;

    public int MaxParallelUpdates { get; set; } = 2;
}

/// <summary>How far the agents go with one choice of <see cref="AgentReach"/>.</summary>
public sealed class ReachOptions
{
    /// <summary>Suggestions of one agent in one turn, nodes below new nodes included.</summary>
    public int ProposalsPerTurn { get; set; }

    /// <summary>Suggestions of all agents in one run. People have to look at every one of them.</summary>
    public int SuggestionsPerRun { get; set; }

    /// <summary>Branches that the same agent may work on at the same time.</summary>
    public int ParallelBranches { get; set; }

    /// <summary>Levels of new nodes that an agent may suggest in one go: 1 is only below existing nodes.</summary>
    public int Levels { get; set; }

    /// <summary>The room for an answer, as a multiple of what the configuration gives an agent.</summary>
    public int OutputFactor { get; set; }
}
