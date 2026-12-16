using System.ComponentModel;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tools;

/// <summary>
/// Keeping the brief of the map: the facts people gave about their situation. This is the one change an
/// agent makes without a suggestion (ADR 0014): it only adds what people said, never removes or rewrites
/// anything, and everybody sees in the chat what was added.
/// </summary>
internal sealed partial class AgentToolbox
{
    private const int MaxFactLength = 300;

    [Description("Adds facts that people gave about their situation to the brief of the map, which every agent reads: who, where, how many, budget, timing, limits. Only what people said, never your own ideas or guesses. One short sentence per fact.")]
    public async Task<string> AddToBriefAsync(
        [Description("The facts, for example 'About 40 guests, mostly families with young children.'")] IReadOnlyList<string> facts,
        CancellationToken cancellationToken)
    {
        if (result.HasAddedToBrief)
        {
            return "You have already added to the brief in this turn.";
        }

        if (await services.Maps.GetAsync(round.TenantId, round.MapId, cancellationToken) is not { } map)
        {
            return MapIsGone;
        }

        var brief = map.Settings.Brief;
        var added = facts
            .Select(fact => fact.Trim())
            .Where(fact => fact.Length is > 0 and <= MaxFactLength
                && !brief.Contains(fact, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (added.Count == 0)
        {
            return "Nothing new was added: the brief already has these facts, or they were empty or too long.";
        }

        var lines = string.Join('\n', added.Select(fact => $"- {fact}"));
        var longer = brief.Length == 0 ? lines : $"{brief}\n{lines}";
        if (longer.Length > MapSettings.MaxBriefLength)
        {
            return $"The brief would be longer than {MapSettings.MaxBriefLength} characters. Nothing was added; ask people to shorten it.";
        }

        if (await services.Maps.UpdateAsync(
                round.TenantId, round.MapId, new MapUpdate(Brief: longer), services.TimeProvider.GetUtcNow(),
                cancellationToken) is not { } updated)
        {
            return MapIsGone;
        }

        result.HasAddedToBrief = true;
        round.Brief = longer;
        await services.Notifier.MapSettingsChangedAsync(updated);
        await services.Notifier.MessagePostedAsync(await services.Chat.PostNoticeAsync(
            round.TenantId, round.MapId, $"{agent.Name} added to the brief:\n{lines}", round.RunId, cancellationToken));
        return $"Added {added.Count} to the brief.";
    }
}
