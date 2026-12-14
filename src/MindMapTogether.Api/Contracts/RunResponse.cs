using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Api.Contracts;

/// <summary>A run of "Let the team work", with what was done until now.</summary>
/// <param name="EndReason">Null while the team is working.</param>
public sealed record RunResponse(
    string MapId,
    string Id,
    RunStatus Status,
    RunEndReason? EndReason,
    int RoundsCompleted,
    int RoundsRequested,
    decimal Budget,
    decimal CostSoFar,
    AcceptancePolicy Policy,
    string? FocusNodeId,
    string? Goal,
    string StartedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    RunCounts Counts,
    IReadOnlyList<RunRound> Rounds)
{
    public static RunResponse From(AgentRun run) => new(
        run.MapId, run.Id, run.Status, run.EndReason, run.RoundsCompleted, run.RoundsRequested, run.Budget,
        run.CostSoFar, run.Policy, run.FocusNodeId, run.Goal, run.StartedBy, run.StartedAt, run.EndedAt,
        run.Counts ?? RunCounts.None, run.Rounds ?? []);
}
