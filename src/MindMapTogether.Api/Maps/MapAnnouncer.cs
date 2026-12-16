using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Maps;

/// <summary>
/// Tells everybody on the map when the owner switches the internet on or off, changes a budget or the layout. That
/// decides where their questions can go and what the agents can still do, so they should not have to find
/// out by themselves.
/// </summary>
internal sealed class MapAnnouncer(
    IMapNotifier notifier, ChatService chat, AgentDispatcher agents, ICostService costs)
{
    public async Task SettingsChangedAsync(ICurrentUser user, Map before, Map after)
    {
        var (old, now) = (before.Settings, after.Settings);
        var isOn = now.WebResearchEnabled;
        var isInternetChanged = old.WebResearchEnabled != isOn;
        if (!isInternetChanged && old.MapBudget == now.MapBudget && old.RunBudget == now.RunBudget
            && old.Layout == now.Layout && old.SuggestRelations == now.SuggestRelations && old.Reach == now.Reach
            && old.Brief == now.Brief && (old.AgentModels ?? []).SequenceEqual(now.AgentModels ?? []))
        {
            return;
        }

        // Not cancelled when the owner closes the page: the setting has been saved.
        await notifier.MapSettingsChangedAsync(after);
        if (old.MapBudget != now.MapBudget)
        {
            await PostAsync(after, $"{user.DisplayName} changed the budget of this map from {Amount(old.MapBudget)} to {Amount(now.MapBudget)}.");
        }

        if (old.RunBudget != now.RunBudget)
        {
            await PostAsync(after, $"{user.DisplayName} changed what the team can use in one run from {Amount(old.RunBudget)} to {Amount(now.RunBudget)}.");
        }

        if (old.Reach != now.Reach)
        {
            await PostAsync(after, $"{user.DisplayName} changed how far the agents go to {ReachText(now.Reach)}.");
        }

        if (!(old.AgentModels ?? []).SequenceEqual(now.AgentModels ?? []))
        {
            await PostAsync(after, $"{user.DisplayName} changed which models the agents use.");
        }

        if (!isInternetChanged)
        {
            return;
        }

        await PostAsync(
            after,
            isOn
                ? $"{user.DisplayName} switched on the internet. The Researcher and the Explorer can now search it. Their questions can leave the EU, and can show what this map is about."
                : $"{user.DisplayName} switched off the internet. The agents only use documents and links now.");
        if (isOn)
        {
            agents.Enqueue(new AgentTrigger(
                after.TenantId, after.Id, user.UserId, AgentTriggerKind.InternetSwitchedOn));
        }
    }

    private string Amount(decimal amount) => BudgetText.Amount(amount, costs.Currency);

    private static string ReachText(AgentReach reach) => reach switch
    {
        AgentReach.Focused => "Focused: a few suggestions, on what is asked",
        AgentReach.Deep => "Deep: every branch, up to three levels deep",
        _ => "Thorough: every main branch, two levels deep",
    };

    private async Task PostAsync(Map map, string text) => await notifier.MessagePostedAsync(
        await chat.PostNoticeAsync(map.TenantId, map.Id, text, runId: null, CancellationToken.None));
}
