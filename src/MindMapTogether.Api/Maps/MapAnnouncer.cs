using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Maps;

/// <summary>
/// Tells everybody on the map when the owner switches the internet on or off. It decides where their
/// questions can go, so they should not have to find out by themselves.
/// </summary>
internal sealed class MapAnnouncer(IMapNotifier notifier, ChatService chat, AgentDispatcher agents)
{
    public async Task SettingsChangedAsync(ICurrentUser user, Map before, Map after)
    {
        var isOn = after.Settings.WebResearchEnabled;
        if (before.Settings.WebResearchEnabled == isOn)
        {
            return;
        }

        // Not cancelled when the owner closes the page: the setting has been saved.
        await notifier.MapSettingsChangedAsync(after);
        await notifier.MessagePostedAsync(await chat.PostNoticeAsync(
            after.TenantId, after.Id,
            isOn
                ? $"{user.DisplayName} switched on the internet. The Researcher and the Explorer can now search it. Their questions can leave the EU, and can show what this map is about."
                : $"{user.DisplayName} switched off the internet. The agents only use documents and links now.",
            runId: null, CancellationToken.None));
        if (isOn)
        {
            agents.Enqueue(new AgentTrigger(
                after.TenantId, after.Id, user.UserId, AgentTriggerKind.InternetSwitchedOn));
        }
    }
}
