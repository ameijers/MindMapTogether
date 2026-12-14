namespace MindMapTogether.Domain.Usage;

/// <summary>The tokens of one model call.</summary>
/// <param name="UserId">The person whose message or run led to the call.</param>
/// <param name="CachedInputTokens">Part of the input tokens.</param>
/// <param name="ReasoningTokens">Part of the output tokens.</param>
/// <param name="EstimatedCost">Null when it has not been calculated (build step 8).</param>
public sealed record UsageRecord(
    string Id,
    string TenantId,
    string MapId,
    string? RunId,
    string UserId,
    string Agent,
    string Deployment,
    long InputTokens,
    long CachedInputTokens,
    long OutputTokens,
    long ReasoningTokens,
    decimal? EstimatedCost,
    string? Currency,
    DateTimeOffset Timestamp);
