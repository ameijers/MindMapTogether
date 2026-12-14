namespace MindMapTogether.Application.Cost;

/// <summary>
/// The prices of everything that agents and documents use. They are typed over from the price list of
/// Azure, so the amounts in the app are estimates; the bill is always right.
/// </summary>
public sealed class CostOptions
{
    public const string Section = "Cost";

    /// <summary>The currency of all prices and budgets.</summary>
    public string Currency { get; set; } = "EUR";

    /// <summary>What one person can use per calendar month (UTC), over all maps together.</summary>
    public decimal UserMonthBudget { get; set; } = 10m;

    /// <summary>Per 1,000 questions that a model sends to the search engine.</summary>
    public decimal InternetSearches { get; set; }

    /// <summary>Per 1,000 searches in the documents of a map.</summary>
    public decimal DocumentSearches { get; set; }

    /// <summary>By the name of a model deployment, or of another service that costs money.</summary>
    public Dictionary<string, ServicePrice> Prices { get; } = new(StringComparer.Ordinal);
}

/// <summary>Tokens are per million, pages per thousand.</summary>
public sealed class ServicePrice
{
    public decimal Input { get; set; }

    public decimal CachedInput { get; set; }

    /// <summary>For input that the model stores for a next call. It comes instead of the price for input.</summary>
    public decimal CacheWrite { get; set; }

    public decimal Output { get; set; }

    public decimal Pages { get; set; }
}
