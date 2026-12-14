using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Runs;

/// <summary>Background: an agent works without taking part in the chat, such as the Builder on the outcome.</summary>
public enum RunMode { Interactive, Autopilot, Background }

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
