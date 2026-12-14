using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Runs;

/// <summary>Background: an agent works without taking part in the chat, such as the Builder on the outcome.</summary>
public enum RunMode { Interactive, Autopilot, Background }

public enum RunStatus { Running, Completed, Stopped, BudgetReached, Failed }

/// <summary>Why a run of "Let the team work" has ended.</summary>
public enum RunEndReason
{
    RoundsDone,

    /// <summary>The Facilitator found that there was nothing useful left to do.</summary>
    Enough,

    /// <summary>A round brought nothing new to the map.</summary>
    NothingNew,

    /// <summary>There is so much to review that more would not help.</summary>
    ManySuggestions,

    BudgetReached,
    StoppedByPerson,
    Failed,

    /// <summary>The app stopped in the middle of the run.</summary>
    Interrupted,
}

/// <param name="CostSoFar">The calculated cost, up to date after every turn of an agent.</param>
/// <param name="Goal">What the person who started it wants the team to focus on.</param>
/// <param name="EndReason">Null while it is running, and for runs that nobody started.</param>
/// <param name="Rounds">What happened; null for runs that nobody started.</param>
/// <param name="Counts">What it brought to the map.</param>
public sealed record AgentRun(
    string Id,
    string TenantId,
    string MapId,
    RunMode Mode,
    int RoundsRequested,
    int RoundsCompleted,
    decimal Budget,
    decimal CostSoFar,
    AcceptancePolicy Policy,
    string? FocusNodeId,
    RunStatus Status,
    string StartedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string? Goal = null,
    RunEndReason? EndReason = null,
    IReadOnlyList<RunRound>? Rounds = null,
    RunCounts? Counts = null);

/// <param name="Plan">Why the Facilitator chose these agents, in one sentence.</param>
public sealed record RunRound(int Number, string Plan, IReadOnlyList<RunTurn> Turns);

/// <summary>What one agent did in a round. During a run, this is not in the chat.</summary>
/// <param name="Agent">The id of the agent.</param>
public sealed record RunTurn(string Agent, string Text, int Suggestions, decimal Cost);

/// <param name="Nodes">New nodes, of any type.</param>
/// <param name="Changes">Suggested changes to what was there already, and new links.</param>
/// <param name="Risks">How many of the nodes are risks.</param>
/// <param name="Accepted">How many of the nodes were accepted without review.</param>
public sealed record RunCounts(int Nodes, int Changes, int Risks, int Accepted)
{
    public static RunCounts None { get; } = new(0, 0, 0, 0);

    public int Total => Nodes + Changes;
}
