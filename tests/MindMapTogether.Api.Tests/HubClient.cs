using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Tests;

/// <summary>Somebody who is connected to the hub and remembers every event they receive.</summary>
internal sealed class HubClient : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly Channel<object> _events = Channel.CreateUnbounded<object>();

    private HubClient(HubConnection connection)
    {
        Connection = connection;
        On<OperationResponse>(nameof(IMapClient.OperationApplied));
        On<OperationRejectedResponse>(nameof(IMapClient.OperationRejected));
        On<ChatMessageResponse>(nameof(IMapClient.ChatMessagePosted));
        On<ChatMessageDeltaResponse>(nameof(IMapClient.ChatMessageDelta));
        On<PresenceResponse>(nameof(IMapClient.PresenceChanged));
        On<DocumentStatusResponse>(nameof(IMapClient.DocumentStatusChanged));
        On<MapSettingsResponse>(nameof(IMapClient.MapSettingsChanged));
        connection.On<TeamStatusResponse>(nameof(IMapClient.TeamStatusChanged), Team.Enqueue);
        connection.On<RunResponse>(nameof(IMapClient.RunStatusChanged), Runs.Enqueue);
        connection.On<UsageResponse>(nameof(IMapClient.UsageUpdated), Usage.Enqueue);
    }

    /// <summary>What the agents were doing. Apart from the rest, because it comes with everything.</summary>
    public ConcurrentQueue<TeamStatusResponse> Team { get; } = new();

    public ConcurrentQueue<RunResponse> Runs { get; } = new();

    public ConcurrentQueue<UsageResponse> Usage { get; } = new();

    public HubConnection Connection { get; }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static async Task<HubClient> ConnectAsync(HubConnection connection)
    {
        var client = new HubClient(connection);
        await connection.StartAsync(Cancel);
        return client;
    }

    public Task<JoinedMapResponse> JoinAsync(string mapId) =>
        Connection.InvokeAsync<JoinedMapResponse>(nameof(MapHub.JoinMap), mapId, Cancel);

    public Task SubmitAsync(string mapId, string clientOpId, OperationPayload payload) =>
        Connection.InvokeAsync(nameof(MapHub.SubmitOperation), mapId, clientOpId, 0L, payload, Cancel);

    public Task<ChatMessageResponse> ChatAsync(string mapId, string clientMessageId, string content) =>
        Connection.InvokeAsync<ChatMessageResponse>(
            nameof(MapHub.SendChatMessage), mapId, new { clientMessageId, content }, Cancel);

    /// <summary>Waits for the next event, which must be of this type. So an unexpected event fails the test.</summary>
    public async Task<T> NextAsync<T>() => (await NextAsync()).ShouldBeOfType<T>();

    public async Task<object> NextAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Timeout);
        return await _events.Reader.ReadAsync(timeout.Token);
    }

    /// <summary>
    /// Proves that nothing is waiting. Events arrive in order, so when the answer to a new call is
    /// here, an earlier event would be here too.
    /// </summary>
    public async Task ShouldHaveNoEventsAsync()
    {
        await Connection.InvokeAsync(nameof(MapHub.LeaveMap), "not-joined", Cancel);
        _events.Reader.TryRead(out var unexpected).ShouldBeFalse($"Unexpected event: {unexpected}");
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();

    private void On<T>(string name) => Connection.On<T>(name, message => _events.Writer.TryWrite(message!));
}
