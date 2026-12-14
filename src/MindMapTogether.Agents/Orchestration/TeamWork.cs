using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// One round of "Let the team work". The agents report here instead of in the chat, and their tools
/// keep to the limits of the run.
/// </summary>
internal sealed class TeamWork(AgentRun run, int maxSuggestions)
{
    private readonly int _before = run.Counts?.Total ?? 0;

    public int RoundsRequested => run.RoundsRequested;

    public decimal Budget => run.Budget;

    public decimal SpentBefore => run.CostSoFar;

    public string? FocusNodeId => run.FocusNodeId;

    /// <summary>Of the whole run, including this round.</summary>
    public RunCounts Counts { get; private set; } = run.Counts ?? RunCounts.None;

    /// <summary>So many suggestions that people would not look at more of them.</summary>
    public bool IsFull => Counts.Total >= maxSuggestions;

    public List<RunTurn> Turns { get; } = [];

    /// <summary>Agents that could not finish their turn. The others go on.</summary>
    public int Failures { get; private set; }

    public bool HasUpdatedOutcome { get; private set; }

    public bool HasBroughtSomething => HasUpdatedOutcome || Counts.Total > _before;

    /// <summary>Whether a node belongs to the branch that the team may work on.</summary>
    public bool Covers(MapState state, Node node) =>
        FocusNodeId is null || node.Id == FocusNodeId
        || state.AncestorsOf(node).Any(ancestor => ancestor.Id == FocusNodeId);

    /// <summary>Whether a change stays within the branch. The top of the branch itself stays where it is.</summary>
    public bool Allows(MapState state, OperationPayload payload)
    {
        if (FocusNodeId is null)
        {
            return true;
        }

        var (inside, below) = payload switch
        {
            AddNodePayload add => (new[] { add.ParentId }, Array.Empty<string>()),
            UpdateNodePayload update => ([update.NodeId], []),
            SetPriorityPayload priority => ([priority.NodeId], []),
            AddEdgePayload edge => ([edge.FromId, edge.ToId], []),
            MoveNodePayload move => ([move.NewParentId], [move.NodeId]),
            MergeNodesPayload merge => ([], [.. merge.NodeIds]),
            _ => ([], []),
        };
        return inside.Concat(below).All(id => state.FindActiveNode(id) is not { } node || Covers(state, node))
            && !below.Contains(FocusNodeId);
    }

    /// <summary>One change at a time: the tools see to that.</summary>
    public void Count(Operation operation)
    {
        switch (operation.Payload)
        {
            case AddNodePayload node:
                Counts = Counts with
                {
                    Nodes = Counts.Nodes + 1,
                    Risks = Counts.Risks + (node.NodeType == NodeType.Risk ? 1 : 0),
                    Accepted = Counts.Accepted + (operation.Status == SuggestionStatus.Accepted ? 1 : 0),
                };
                break;
            case UpdateOutcomePayload:
                HasUpdatedOutcome = true;
                break;
            default:
                Counts = Counts with { Changes = Counts.Changes + 1 };
                break;
        }
    }

    /// <summary>Is called after every turn.</summary>
    public Func<Task>? Reported { get; set; }

    public Task ReportAsync(RunTurn turn, bool hasFailed = false)
    {
        Failures += hasFailed ? 1 : 0;
        Turns.Add(turn);
        return Reported?.Invoke() ?? Task.CompletedTask;
    }
}

/// <summary>A run that is going on, for as long as it takes.</summary>
internal sealed class TeamRun(AgentRun run) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The latest version of what is stored.</summary>
    public AgentRun Run { get; set; } = run;

    public CancellationToken Stopped => _stop.Token;

    /// <summary>Name of the person who stopped it.</summary>
    public string? StoppedBy { get; private set; }

    public void Stop(string name)
    {
        StoppedBy ??= name;
        _stop.Cancel();
    }

    public void Dispose() => _stop.Dispose();
}
