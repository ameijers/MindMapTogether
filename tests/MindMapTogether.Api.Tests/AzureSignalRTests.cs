using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Application;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Tests;

/// <summary>
/// The hub with a real Azure SignalR Service in between, which passes on who somebody is and which
/// group they are in. Only runs when MINDMAP_TEST_SIGNALR_ENDPOINT is set (README section 19).
/// </summary>
public sealed class AzureSignalRTests
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMinutes(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_people_work_together_through_the_service()
    {
        var endpoint = Environment.GetEnvironmentVariable("MINDMAP_TEST_SIGNALR_ENDPOINT");
        Assert.SkipWhen(string.IsNullOrEmpty(endpoint), "MINDMAP_TEST_SIGNALR_ENDPOINT is not set.");

        // The service sends clients to another address, so this needs a server on a real port.
        await using var factory = new ApiFactory().With(SignalRSetup.EndpointSetting, endpoint);
        factory.UseKestrel(0);
        factory.StartServer();
        var mapId = factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Viewer)]);

        await using var alice = await ConnectAsync(factory, "alice");
        await using var bob = await ConnectAsync(factory, "bob");
        await using var stranger = await ConnectAsync(factory, "stranger");
        (await alice.JoinAsync(mapId)).MyRole.ShouldBe(MapRole.Owner);
        (await bob.JoinAsync(mapId)).MyRole.ShouldBe(MapRole.Viewer);
        (await alice.NextAsync<PresenceResponse>()).UserId.ShouldBe("bob");
        await Should.ThrowAsync<Microsoft.AspNetCore.SignalR.HubException>(() => stranger.JoinAsync(mapId));

        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Idea"));
        foreach (var client in new[] { alice, bob })
        {
            var operation = await client.NextAsync<OperationResponse>();
            operation.Actor.Id.ShouldBe("alice");
            operation.Changes.Nodes.ShouldHaveSingleItem().Label.ShouldBe("Idea");
        }

        await bob.SubmitAsync(mapId, "c2", new AddNodePayload("b", "root", "Not allowed"));
        (await bob.NextAsync<OperationRejectedResponse>()).ClientOpId.ShouldBe("c2");

        await bob.ChatAsync(mapId, "m1", "Hello");
        (await alice.NextAsync<ChatMessageResponse>()).Author.DisplayName.ShouldBe("Name of bob");

        await stranger.ShouldHaveNoEventsAsync();
    }

    /// <summary>The API needs a moment to connect to the service; until then it refuses clients.</summary>
    private static async Task<HubClient> ConnectAsync(ApiFactory factory, string userId)
    {
        var deadline = DateTime.UtcNow + ConnectTimeout;
        while (true)
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(new Uri(factory.ClientOptions.BaseAddress, MapHub.Path), options =>
                    options.AccessTokenProvider = () => Task.FromResult<string?>(TestTokens.For(userId)))
                .AddJsonProtocol(options => MapJson.Configure(options.PayloadSerializerOptions))
                .Build();
            try
            {
                return await HubClient.ConnectAsync(connection);
            }
            catch (HttpRequestException) when (DateTime.UtcNow < deadline)
            {
                await connection.DisposeAsync();
                await Task.Delay(TimeSpan.FromSeconds(2), Cancel);
            }
        }
    }
}
