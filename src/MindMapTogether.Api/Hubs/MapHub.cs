using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Security;
using MindMapTogether.Application;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Hubs;

/// <summary>
/// Live collaboration on a map (README section 14). A connection works on one map at a time. Access
/// is checked again for every change and message, because a role can change while somebody is connected.
/// </summary>
public sealed class MapHub(
    MapService maps,
    ChatService chat,
    OperationEngine engine,
    PresenceTracker presence,
    HubMapNotifier notifier,
    AgentDispatcher agents,
    AutopilotService autopilot,
    ICostService costs,
    OutcomeKeeper outcomes) : Hub<IMapClient>
{
    public const string Path = "/hubs/map";

    private const int MaxSelectedNodes = 100;

    private static readonly JsonSerializerOptions JsonOptions = MapJson.CreateOptions();

    private ClaimsCurrentUser CurrentUser => new(
        Context.User ?? throw new InvalidOperationException("The connection has no user."));

    public async Task<JoinedMapResponse> JoinMap(string mapId)
    {
        var user = CurrentUser;
        var map = Require(await maps.GetAsync(user, mapId, Context.ConnectionAborted));

        await LeaveCurrentMapAsync(user.TenantId);

        // First the group and then the version, so that no operation falls in between.
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupOf(user.TenantId, map.Id));
        var present = presence.On(user.TenantId, map.Id);
        var me = presence.Join(Context.ConnectionId, user, map.Id);
        await Clients.OthersInGroup(GroupOf(user.TenantId, map.Id)).PresenceChanged(me);

        var state = Require(await maps.GetStateAsync(user, map.Id, Context.ConnectionAborted));
        var run = await autopilot.FindCurrentAsync(user.TenantId, map.Id, Context.ConnectionAborted);
        var cost = await costs.GetMapCostAsync(user.TenantId, map.Id, Context.ConnectionAborted);
        agents.Enqueue(new AgentTrigger(user.TenantId, map.Id, user.UserId, AgentTriggerKind.PersonJoined));
        return new JoinedMapResponse(
            map.Id, state.Version, map.RoleOf(user.UserId) ?? MapRole.Viewer, me.PresenceId, present,
            notifier.WritingOn(user.TenantId, map.Id), notifier.TeamOn(user.TenantId, map.Id),
            MapSettingsResponse.From(map), new UsageResponse(map.Id, cost, costs.Currency),
            run is null ? null : RunResponse.From(run));
    }

    public async Task LeaveMap(string mapId)
    {
        if (presence.Find(Context.ConnectionId)?.MapId == mapId)
        {
            await LeaveCurrentMapAsync(CurrentUser.TenantId);
        }
    }

    /// <summary>
    /// The answer comes as an OperationApplied event for everybody on the map, or as an
    /// OperationRejected event for the caller. Both contain the client operation id.
    /// </summary>
    /// <param name="payload">An operation payload; its "kind" is the type of operation.</param>
    public async Task SubmitOperation(string mapId, string clientOpId, long baseVersion, JsonElement payload)
    {
        var user = CurrentUser;
        EnsureJoined(mapId);

        if (string.IsNullOrWhiteSpace(clientOpId) || Parse(payload) is not { } parsed)
        {
            await Clients.Caller.OperationRejected(new OperationRejectedResponse(
                mapId, clientOpId, RejectionReason.InvalidPayload, "This is not a valid operation."));
            return;
        }

        // Not cancelled when the sender disconnects: once saved, everybody else must hear about it.
        var result = await engine.SubmitAsync(
            new OperationIntent(user.TenantId, mapId, user.Actor, clientOpId, baseVersion, parsed),
            CancellationToken.None);

        switch (result)
        {
            case SubmitResult.Applied { IsResend: true } applied:
                await Clients.Caller.OperationApplied(OperationResponse.From(applied.Operation));
                break;
            case SubmitResult.Applied applied:
                await notifier.OperationAppliedAsync(applied.Operation);
                await FollowUpAsync(applied.Operation);
                break;
            case SubmitResult.Rejected rejected:
                await Clients.Caller.OperationRejected(new OperationRejectedResponse(
                    mapId, clientOpId, rejected.Rejection.Reason, rejected.Rejection.Message));
                break;
        }
    }

    /// <summary>Returns the stored message. The others on the map, and the caller, also get it as an event.</summary>
    public async Task<ChatMessageResponse> SendChatMessage(string mapId, NewChatMessage message)
    {
        var user = CurrentUser;
        EnsureJoined(mapId);

        var posted = Require(await chat.PostAsync(user, mapId, message, CancellationToken.None));
        if (posted.IsNew)
        {
            await notifier.MessagePostedAsync(posted.Message);
            agents.Enqueue(new AgentTrigger(user.TenantId, mapId, user.UserId, AgentTriggerKind.Message, posted.Message.Id));
        }

        return ChatMessageResponse.From(posted.Message);
    }

    public async Task Typing(string mapId, bool isTyping)
    {
        EnsureJoined(mapId);
        await UpdatePresenceAsync(current => current with { IsTyping = isTyping });
    }

    /// <param name="cursor">Position on the canvas; null when the pointer is not on it.</param>
    public async Task UpdatePresence(string mapId, Position? cursor, IReadOnlyList<string>? selectedNodeIds)
    {
        EnsureJoined(mapId);
        if (cursor is not null && !(double.IsFinite(cursor.X) && double.IsFinite(cursor.Y)))
        {
            throw new HubException("A cursor must consist of two finite numbers.");
        }

        var selection = selectedNodeIds ?? [];
        if (selection.Count > MaxSelectedNodes || selection.Any(id => id is not { Length: <= PayloadLimits.MaxIdLength }))
        {
            throw new HubException($"A selection can have at most {MaxSelectedNodes} valid node ids.");
        }

        await UpdatePresenceAsync(current => current with { Cursor = cursor, SelectedNodeIds = selection });
    }

    /// <summary>Lets the team work. Everybody on the map follows it through RunStatusChanged events.</summary>
    public async Task<RunResponse> StartRun(string mapId, NewRun run)
    {
        EnsureJoined(mapId);
        return RunResponse.From(Require(await autopilot.StartAsync(
            CurrentUser, mapId, run, CancellationToken.None)));
    }

    /// <summary>The run has ended when the RunStatusChanged event says so.</summary>
    public async Task StopRun(string mapId)
    {
        EnsureJoined(mapId);
        Require(await autopilot.StopAsync(CurrentUser, mapId, CancellationToken.None));
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await LeaveCurrentMapAsync(CurrentUser.TenantId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Starts with the tenant, so that a group never spans two tenants.</summary>
    internal static string GroupOf(string tenantId, string mapId) => $"{tenantId}/{mapId}";

    /// <summary>What has to happen after a change, besides showing it to everybody.</summary>
    private async Task FollowUpAsync(AppliedOperation applied)
    {
        agents.OperationApplied(applied);
        outcomes.OperationApplied(applied);

        var (operation, discarded) = (applied.Operation, applied.Changes.CountDiscardedProposals(applied.Operation.Payload));
        if (discarded > 0)
        {
            await notifier.MessagePostedAsync(await chat.PostNoticeAsync(
                operation.TenantId, operation.MapId,
                discarded == 1
                    ? "1 suggestion was dropped, because what it was about is no longer on the map."
                    : $"{discarded} suggestions were dropped, because what they were about is no longer on the map.",
                runId: null, CancellationToken.None));
        }
    }

    private async Task LeaveCurrentMapAsync(string tenantId)
    {
        if (presence.Leave(Context.ConnectionId) is { } left)
        {
            var group = GroupOf(tenantId, left.MapId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
            await Clients.OthersInGroup(group).PresenceChanged(left);
        }
    }

    private async Task UpdatePresenceAsync(Func<PresenceResponse, PresenceResponse> change)
    {
        if (presence.Update(Context.ConnectionId, change) is { } changed)
        {
            await Clients.OthersInGroup(GroupOf(CurrentUser.TenantId, changed.MapId)).PresenceChanged(changed);
        }
    }

    private void EnsureJoined(string mapId)
    {
        if (string.IsNullOrEmpty(mapId) || presence.Find(Context.ConnectionId)?.MapId != mapId)
        {
            throw new HubException("Join this map first.");
        }
    }

    private static OperationPayload? Parse(JsonElement payload)
    {
        try
        {
            return payload.Deserialize<OperationPayload>(JsonOptions);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static T Require<T>(ServiceResult<T> result)
        where T : class => result.Value ?? throw new HubException(result.Error);
}
