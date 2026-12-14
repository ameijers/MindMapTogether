using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Documents;

namespace MindMapTogether.Api.Cost;

internal static class CostSetup
{
    /// <summary>The app does not start without the prices of everything it uses: it could not stop in time.</summary>
    public static WebApplicationBuilder AddCosts(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<CostOptions>()
            .BindConfiguration(CostOptions.Section)
            .Validate(
                options => options.Currency.Length == 3 && options.UserMonthBudget >= 0
                    && options is { InternetSearches: > 0, DocumentSearches: > 0 }
                    && options.Prices.Values.All(price =>
                        price is { Input: >= 0, CachedInput: >= 0, CacheWrite: >= 0, Output: >= 0, Pages: >= 0 }),
                $"{CostOptions.Section} needs a currency of three letters, the price of searches, and no negative amounts.")
            .Validate<AgentRegistry, AgentRuntimeOptions>(
                (options, agents, runtime) => agents.All.Select(agent => agent.Deployment)
                    .Append(runtime.LightDeployment)
                    .All(deployment => options.Prices.TryGetValue(deployment, out var price)
                        && price is { Input: > 0, CachedInput: > 0, CacheWrite: > 0, Output: > 0 }),
                $"{CostOptions.Section}:{nameof(CostOptions.Prices)} must have all four prices of every model deployment that an agent uses.")
            .Validate(
                options => DocumentWorker.PaidServices.All(options.Prices.ContainsKey),
                $"{CostOptions.Section}:{nameof(CostOptions.Prices)} must have {string.Join(", ", DocumentWorker.PaidServices)}.")
            .ValidateOnStart();
        builder.Services.AddSingleton<ICostService, CostService>();
        builder.Services.AddSingleton<CostOverviewService>();
        return builder;
    }
}
