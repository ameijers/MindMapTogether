using Microsoft.Extensions.Options;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Usage;

namespace MindMapTogether.Application.Cost;

/// <param name="Agent">The id of an agent, or another name for what was used outside a conversation.</param>
/// <param name="Service">A model deployment, or another service that costs money.</param>
public sealed record CostItem(string Agent, string Service, decimal Cost);

/// <summary>What was used until now, the most expensive first.</summary>
public sealed record CostOverview(decimal Total, decimal Budget, string Currency, IReadOnlyList<CostItem> Items);

/// <summary>
/// Shows people what the agents cost. Everybody on a map can see the cost of that map. What a person
/// uses over all maps together is only for that person.
/// </summary>
public sealed class CostOverviewService(
    IMapAuthorization authorization, IMapRepository maps, IUsageRepository usage, ICostService costs,
    IOptions<CostOptions> options, TimeProvider timeProvider)
{
    public async Task<ServiceResult<CostOverview>> GetMapAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        var decision = await authorization.CheckAsync(
            user.TenantId, mapId, user.Actor, MapAccess.Read, cancellationToken);
        if (ServiceResult.Refuse<CostOverview>(decision) is { } refusal)
        {
            return refusal;
        }

        return await maps.GetAsync(user.TenantId, mapId, cancellationToken) is { } map
            ? ServiceResult.Ok(Create(
                await usage.SumForMapAsync(user.TenantId, mapId, cancellationToken), map.Settings.MapBudget))
            : ServiceResult.NotFound<CostOverview>();
    }

    /// <summary>This calendar month, in UTC.</summary>
    public async Task<CostOverview> GetMineAsync(ICurrentUser user, CancellationToken cancellationToken)
    {
        var month = CostService.StartOfMonth(timeProvider.GetUtcNow());
        return Create(
            await usage.SumForUserAsync(user.TenantId, user.UserId, month, month.AddMonths(1), cancellationToken),
            options.Value.UserMonthBudget);
    }

    private CostOverview Create(IReadOnlyList<UsageSum> sums, decimal budget)
    {
        List<CostItem> items =
        [
            .. sums.Select(sum => new CostItem(sum.Agent, sum.Service, costs.CostOf(sum)))
                .OrderByDescending(item => item.Cost).ThenBy(item => item.Agent, StringComparer.Ordinal),
        ];
        return new CostOverview(items.Sum(item => item.Cost), budget, costs.Currency, items);
    }
}
