using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Cost;

public enum BudgetKind
{
    /// <summary>The budget that somebody gave to one run of "Let the team work".</summary>
    Run,

    Map,

    /// <summary>The budget of one person for this month, over all maps.</summary>
    Person,
}

/// <summary>Calculates what the app uses, and knows when a budget is used up.</summary>
public interface ICostService
{
    string Currency { get; }

    /// <summary>
    /// Calculates the cost of something that was used, and stores it. Never fails: what people are
    /// waiting for should not get lost because the bookkeeping went wrong.
    /// </summary>
    /// <returns>The cost; 0 when there is no price for it.</returns>
    Task<decimal> RecordAsync(string tenantId, UsageRecord record);

    /// <summary>What was used for a map until now.</summary>
    Task<decimal> GetMapCostAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    /// <summary>The budget that does not allow anything more for this person on this map; null when there is none.</summary>
    Task<BudgetKind?> FindUsedUpAsync(Map map, string userId, CancellationToken cancellationToken);

    decimal CostOf(UsageSum sum);

    /// <summary>The price of something that has not been used yet, for an estimate.</summary>
    decimal CostOf(string service, UsageAmounts amounts);
}
