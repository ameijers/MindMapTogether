using System.Globalization;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Cost;

/// <summary>How the app tells people that a budget is used up, and what they can do about it.</summary>
public static class BudgetText
{
    /// <summary>For the chat, when agents were asked for something.</summary>
    public static string ForAgents(BudgetKind kind, Map map, string currency) => kind switch
    {
        BudgetKind.Map =>
            $"The agents have stopped, because this map has used its budget of {Amount(map.Settings.MapBudget, currency)}. {OwnerOf(map)} can raise it under the cost at the top. Until then you can go on without them.",
        BudgetKind.Person =>
            "The agents have stopped, because the person they work for has used up their budget for this month. Others on this map can still ask them something.",
        _ => "The agents have stopped, because the budget of this run is used up.",
    };

    /// <summary>For a document that could not be read.</summary>
    public static string ForDocument(BudgetKind kind, Map map, string currency) => kind == BudgetKind.Map
        ? $"This was not read, because the map has used its budget of {Amount(map.Settings.MapBudget, currency)}. {OwnerOf(map)} can raise it; then try again."
        : "This was not read, because the person who added it has used up their budget for this month.";

    public static string Amount(decimal amount, string currency)
    {
        var number = amount.ToString("0.00", CultureInfo.InvariantCulture);
        return currency switch
        {
            "EUR" => $"€{number}",
            "USD" => $"${number}",
            "GBP" => $"£{number}",
            _ => $"{number} {currency}",
        };
    }

    private static string OwnerOf(Map map) =>
        map.Members.FirstOrDefault(member => member.Role == MapRole.Owner)?.DisplayName is { Length: > 0 } name
            ? name
            : "The owner";
}
