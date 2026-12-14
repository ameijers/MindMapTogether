using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Usage;

public interface IUsageRepository
{
    Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken);

    /// <summary>Everything that was used for one map, per agent and service.</summary>
    Task<IReadOnlyList<UsageSum>> SumForMapAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    /// <summary>What one person has led to on all maps, from a moment up to another, per agent and service.</summary>
    Task<IReadOnlyList<UsageSum>> SumForUserAsync(
        string tenantId, string userId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
}

/// <param name="Service">A model deployment, or another service that costs money.</param>
/// <param name="Cost">The total of what had a price when it was stored.</param>
/// <param name="Unpriced">What had no price then.</param>
public sealed record UsageSum(string Agent, string Service, decimal Cost, UsageAmounts Unpriced);

/// <summary>What was used, in the units that the services charge.</summary>
/// <param name="InputTokens">All of them, including those from and to the cache.</param>
/// <param name="OutputTokens">Including the tokens for reasoning.</param>
public sealed record UsageAmounts(
    long InputTokens = 0,
    long CachedInputTokens = 0,
    long CacheWriteTokens = 0,
    long OutputTokens = 0,
    long Pages = 0,
    long Searches = 0,
    long DocumentSearches = 0)
{
    public static UsageAmounts Of(UsageRecord record) => new(
        record.InputTokens, record.CachedInputTokens, record.CacheWriteTokens, record.OutputTokens,
        record.Pages ?? 0, record.Searches ?? 0, record.DocumentSearches ?? 0);
}
