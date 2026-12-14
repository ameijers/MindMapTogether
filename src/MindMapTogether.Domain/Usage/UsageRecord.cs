namespace MindMapTogether.Domain.Usage;

/// <summary>What one call to a paid service used: the tokens of a model, pages that were read, or searches.</summary>
/// <param name="UserId">The person whose message or run led to the call.</param>
/// <param name="CachedInputTokens">Part of the input tokens.</param>
/// <param name="ReasoningTokens">Part of the output tokens.</param>
/// <param name="Pages">Pages of a document that were read; null for a model call.</param>
/// <param name="EstimatedCost">Null when there was no price for it, as for everything from before build step 8.</param>
/// <param name="Searches">Searches on the internet that the model did in this call; null when there were none.</param>
/// <param name="CacheWriteTokens">Part of the input tokens: stored by the model for a next call, at a higher price.</param>
/// <param name="DocumentSearches">Searches in the documents of the map; null when there were none.</param>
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
    DateTimeOffset Timestamp,
    int? Pages = null,
    int? Searches = null,
    long CacheWriteTokens = 0,
    int? DocumentSearches = null);
