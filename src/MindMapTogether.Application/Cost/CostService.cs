using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Cost;

/// <summary>
/// Reads the totals of a map and a person once, and keeps them up to date in memory after that, so
/// that a budget can be checked before every call. That is right as long as one instance of the API
/// runs, like presence and the agents themselves (README section 8).
/// </summary>
public sealed partial class CostService(
    IUsageRepository usage, IOptions<CostOptions> options, TimeProvider timeProvider, ILogger<CostService> logger)
    : ICostService
{
    private const decimal TokensPerUnit = 1_000_000m;
    private const decimal ItemsPerUnit = 1_000m;

    /// <summary>Enough for the price of a single token, and still readable in the database.</summary>
    private const int Decimals = 8;

    private readonly CostOptions _options = options.Value;
    private readonly ConcurrentDictionary<TotalKey, Lazy<Task<Total>>> _totals = new();

    public string Currency => _options.Currency;

    public async Task<decimal> RecordAsync(string tenantId, UsageRecord record)
    {
        decimal? cost = FindCost(record.Deployment, UsageAmounts.Of(record)) is { } found
            ? Math.Round(found, Decimals)
            : null;
        if (cost is null)
        {
            LogNoPrice(record.Deployment);
        }
        else
        {
            AppMetrics.CostRecorded(record.Agent, record.Deployment, cost.Value);
        }

        try
        {
            // First the totals and then the record, or it could be in there twice. Not cancelled: it has been used.
            var map = await MapTotalAsync(tenantId, record.MapId);
            var month = await MonthTotalAsync(tenantId, record.UserId, record.Timestamp);
            map.Add(cost ?? 0);
            month.Add(cost ?? 0);
            await usage.AddAsync(
                tenantId, record with { EstimatedCost = cost, Currency = cost is null ? null : Currency },
                CancellationToken.None);
        }
#pragma warning disable CA1031 // See the interface: this never fails.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogNotRecorded(exception, record.Deployment);
        }

        return cost ?? 0;
    }

    public async Task<decimal> GetMapCostAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        (await MapTotalAsync(tenantId, mapId).WaitAsync(cancellationToken)).Amount;

    public async Task<BudgetKind?> FindUsedUpAsync(Map map, string userId, CancellationToken cancellationToken)
    {
        if (await GetMapCostAsync(map.TenantId, map.Id, cancellationToken) >= map.Settings.MapBudget)
        {
            return BudgetKind.Map;
        }

        var month = await MonthTotalAsync(map.TenantId, userId, timeProvider.GetUtcNow()).WaitAsync(cancellationToken);
        return month.Amount >= _options.UserMonthBudget ? BudgetKind.Person : null;
    }

    public decimal CostOf(UsageSum sum) => sum.Cost + CostOf(sum.Service, sum.Unpriced);

    public decimal CostOf(string service, UsageAmounts amounts) => FindCost(service, amounts) ?? 0;

    /// <summary>The first day of a month, in UTC like everything that is stored.</summary>
    internal static DateTimeOffset StartOfMonth(DateTimeOffset moment) =>
        new(moment.UtcDateTime.Year, moment.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Null when there is no price for the service.</summary>
    private decimal? FindCost(string service, UsageAmounts amounts)
    {
        if (!_options.Prices.TryGetValue(service, out var price))
        {
            // Searching in documents has no other price than that of the search itself.
            return amounts with { DocumentSearches = 0 } == new UsageAmounts()
                ? amounts.DocumentSearches * _options.DocumentSearches / ItemsPerUnit
                : null;
        }

        var input = Math.Max(amounts.InputTokens - amounts.CachedInputTokens - amounts.CacheWriteTokens, 0);
        return ((input * price.Input)
                + (amounts.CachedInputTokens * price.CachedInput)
                + (amounts.CacheWriteTokens * price.CacheWrite)
                + (amounts.OutputTokens * price.Output)) / TokensPerUnit
            + (((amounts.Pages * price.Pages)
                + (amounts.Searches * _options.InternetSearches)
                + (amounts.DocumentSearches * _options.DocumentSearches)) / ItemsPerUnit);
    }

    private Task<Total> MapTotalAsync(string tenantId, string mapId) => TotalAsync(
        new TotalKey(tenantId, mapId, UserId: null, Month: default),
        () => usage.SumForMapAsync(tenantId, mapId, CancellationToken.None));

    private Task<Total> MonthTotalAsync(string tenantId, string userId, DateTimeOffset moment)
    {
        var month = StartOfMonth(moment);
        return TotalAsync(
            new TotalKey(tenantId, MapId: null, userId, month),
            () => usage.SumForUserAsync(tenantId, userId, month, month.AddMonths(1), CancellationToken.None));
    }

    /// <summary>Not cancelled when the first one who asks goes away: others can be waiting for the same total.</summary>
    private async Task<Total> TotalAsync(TotalKey key, Func<Task<IReadOnlyList<UsageSum>>> read)
    {
        var total = _totals.GetOrAdd(
            key, _ => new Lazy<Task<Total>>(async () => new Total((await read()).Sum(CostOf))));
        try
        {
            return await total.Value;
        }
        catch
        {
            // Try again next time.
            _totals.TryRemove(new KeyValuePair<TotalKey, Lazy<Task<Total>>>(key, total));
            throw;
        }
    }

    [LoggerMessage(LogLevel.Warning, "There is no price for {Service}, so its cost is not counted.")]
    private partial void LogNoPrice(string service);

    [LoggerMessage(LogLevel.Error, "The use of {Service} could not be stored.")]
    private partial void LogNotRecorded(Exception exception, string service);

    private readonly record struct TotalKey(string TenantId, string? MapId, string? UserId, DateTimeOffset Month);

    private sealed class Total(decimal amount)
    {
        private readonly Lock _lock = new();
        private decimal _amount = amount;

        public decimal Amount
        {
            get
            {
                lock (_lock)
                {
                    return _amount;
                }
            }
        }

        public void Add(decimal amount)
        {
            lock (_lock)
            {
                _amount += amount;
            }
        }
    }
}
