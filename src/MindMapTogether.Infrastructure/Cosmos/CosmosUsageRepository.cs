using Microsoft.Azure.Cosmos;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosUsageRepository(CosmosContainers containers) : IUsageRepository
{
    private static readonly string SelectSums =
        $"""
        SELECT c.usage.agent AS agent, c.usage.deployment AS service,
            SUM(IS_NUMBER(c.usage.estimatedCost) ? c.usage.estimatedCost : 0) AS cost,
            {SumUnpriced("inputTokens")}, {SumUnpriced("cachedInputTokens")}, {SumUnpriced("cacheWriteTokens")},
            {SumUnpriced("outputTokens")}, {SumUnpriced("pages")}, {SumUnpriced("searches")},
            {SumUnpriced("documentSearches")}
        FROM c
        """;

    private const string PerAgentAndService = "GROUP BY c.usage.agent, c.usage.deployment";

    public async Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken)
    {
        if (record.TenantId != tenantId)
        {
            throw new ArgumentException("The usage must belong to this tenant.", nameof(record));
        }

        await containers.Usage.CreateItemAsync(
            new UsageDocument(record.Id, tenantId, record.MapId, record), CosmosContainers.TenantKey(tenantId),
            cancellationToken: cancellationToken);
    }

    public Task<IReadOnlyList<UsageSum>> SumForMapAsync(
        string tenantId, string mapId, CancellationToken cancellationToken) =>
        SumAsync(
            tenantId,
            new QueryDefinition($"{SelectSums} WHERE c.mapId = @mapId {PerAgentAndService}")
                .WithParameter("@mapId", mapId),
            cancellationToken);

    /// <summary>Moments are stored in UTC, in a notation that sorts as text.</summary>
    public Task<IReadOnlyList<UsageSum>> SumForUserAsync(
        string tenantId, string userId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken) =>
        SumAsync(
            tenantId,
            new QueryDefinition(
                $"""
                {SelectSums}
                WHERE c.usage.userId = @userId AND c.usage.timestamp >= @from AND c.usage.timestamp < @until
                {PerAgentAndService}
                """)
                .WithParameter("@userId", userId)
                .WithParameter("@from", from.ToUniversalTime())
                .WithParameter("@until", until.ToUniversalTime()),
            cancellationToken);

    private static string SumUnpriced(string field) =>
        $"SUM(IS_NUMBER(c.usage.estimatedCost) OR NOT IS_NUMBER(c.usage.{field}) ? 0 : c.usage.{field}) AS {field}";

    private async Task<IReadOnlyList<UsageSum>> SumAsync(
        string tenantId, QueryDefinition query, CancellationToken cancellationToken)
    {
        var rows = await containers.Usage.QueryAsync<SumRow>(
            CosmosContainers.TenantKey(tenantId), query, cancellationToken);
        return [.. rows.Select(row => new UsageSum(
            row.Agent, row.Service, row.Cost,
            new UsageAmounts(
                (long)row.InputTokens, (long)row.CachedInputTokens, (long)row.CacheWriteTokens, (long)row.OutputTokens,
                (long)row.Pages, (long)row.Searches, (long)row.DocumentSearches)))];
    }

    /// <summary>The database adds up with decimals, also where there are none.</summary>
    private sealed record SumRow(
        string Agent, string Service, decimal Cost, decimal InputTokens, decimal CachedInputTokens,
        decimal CacheWriteTokens, decimal OutputTokens, decimal Pages, decimal Searches, decimal DocumentSearches);
}
