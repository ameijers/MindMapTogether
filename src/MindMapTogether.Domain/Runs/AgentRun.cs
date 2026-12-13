using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Runs;

public enum RunMode { Interactive, Autopilot }

public enum RunStatus { Running, Completed, Stopped, BudgetReached, Failed }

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
    DateTimeOffset? EndedAt);
