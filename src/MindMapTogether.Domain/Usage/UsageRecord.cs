namespace MindMapTogether.Domain.Usage;

public sealed record UsageRecord(
    string Id,
    string TenantId,
    string MapId,
    string? RunId,
    string UserId,
    string Agent,
    string Deployment,
    int InputTokens,
    int CachedInputTokens,
    int OutputTokens,
    decimal EstimatedCost,
    string Currency,
    DateTimeOffset Timestamp);
