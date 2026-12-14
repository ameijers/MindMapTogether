using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using MindMapTogether.Agents.Tests;
using MindMapTogether.Api.Agents;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Domain.Maps;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Api.Tests;

/// <summary>Agents in the running API, with a fake model.</summary>
public sealed class AgentTests : IAsyncDisposable
{
    private readonly FakeChatModel _model = new();
    private readonly ApiFactory _factory;

    public AgentTests() => _factory = new ApiFactory { Models = _model }.With("AgentRuntime:Pause", "00:00:00.001");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Everybody_on_the_map_sees_the_answer_and_the_suggestions()
    {
        _model.Script(
            "explorer",
            Use(("propose_nodes", new { nodes = new[] { new { parentId = "n1", label = "Soup day", type = "Idea" } } })),
            Text("What about soup?"));
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Viewer)]);
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        await alice.JoinAsync(mapId);
        await bob.JoinAsync(mapId);
        await alice.NextAsync<PresenceResponse>();

        await alice.Connection.InvokeAsync<ChatMessageResponse>(
            nameof(MapHub.SendChatMessage), mapId,
            new { clientMessageId = "m1", content = "@Explorer ideas?", mentions = new List<string> { "explorer" } },
            Cancel);

        foreach (var client in new[] { alice, bob })
        {
            (await client.NextAsync<ChatMessageResponse>()).Author.Id.ShouldBe("alice");
            var start = await client.NextAsync<ChatMessageDeltaResponse>();
            (start.Delta, start.Author.Id, start.IsCancelled).ShouldBe(("", "explorer", false));

            var operation = await client.NextAsync<OperationResponse>();
            operation.Status.ShouldBe(SuggestionStatus.Proposed);
            operation.Changes.Nodes.ShouldHaveSingleItem().Label.ShouldBe("Soup day");

            object next = await client.NextAsync();
            while (next is ChatMessageDeltaResponse)
            {
                next = await client.NextAsync();
            }

            var message = next.ShouldBeOfType<ChatMessageResponse>();
            message.Id.ShouldBe(start.MessageId);
            message.Content.ShouldBe("What about soup?");
            message.RunId.ShouldBe(operation.RunId);
        }
    }

    [Fact]
    public async Task Somebody_who_joins_halfway_sees_that_an_agent_is_writing()
    {
        var mayFinish = new TaskCompletionSource();
        _model.Script("explorer", async (call, cancellationToken) =>
        {
            await mayFinish.Task.WaitAsync(cancellationToken);
            return await Text("What about soup?")(call, cancellationToken);
        });
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        (await alice.JoinAsync(mapId)).Writing.ShouldBeNull();
        await alice.Connection.InvokeAsync<ChatMessageResponse>(
            nameof(MapHub.SendChatMessage), mapId,
            new { clientMessageId = "m1", content = "@Explorer ideas?", mentions = new List<string> { "explorer" } },
            Cancel);
        await alice.NextAsync<ChatMessageResponse>();
        var start = await alice.NextAsync<ChatMessageDeltaResponse>();

        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        (await bob.JoinAsync(mapId)).Writing.ShouldNotBeNull().MessageId.ShouldBe(start.MessageId);

        mayFinish.SetResult();
        while (await bob.NextAsync() is not ChatMessageResponse)
        {
        }

        (await bob.JoinAsync(mapId)).Writing.ShouldBeNull();
    }

    [Fact]
    public async Task New_map_gets_a_welcome_with_questions()
    {
        _model.Script(
            "facilitator",
            Use(("ask_humans", new { questions = new[] { new { question = "Who is it for?" } } })),
            Text("Welcome!"));
        using var client = _factory.ClientOf("alice");

        var created = await client.PostAsJsonAsync("/api/maps", new { title = "Lunch club" }, Cancel);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        string messages;
        do
        {
            await Task.Delay(50, timeout.Token);
            messages = await client.GetStringAsync($"{created.Headers.Location}/messages", timeout.Token);
        }
        while (messages == "[]");
        messages.ShouldContain("Welcome!");
        messages.ShouldContain("Who is it for?");
    }

    [Fact]
    public async Task Web_app_gets_the_agents_that_can_be_used()
    {
        using var client = _factory.ClientOf("alice");
        var agents = await client.GetFromJsonAsync<List<AgentResponse>>("/api/agents", Cancel);
        agents.ShouldNotBeNull().Select(agent => (agent.Id, agent.Name, agent.Color))
            .ShouldBe([("facilitator", "Facilitator", "blue"), ("explorer", "Explorer", "teal")]);

        await using var withoutModels = new ApiFactory();
        using var other = withoutModels.ClientOf("alice");
        (await other.GetStringAsync("/api/agents", Cancel)).ShouldBe("[]");

        using var stranger = _factory.ClientOf(null);
        (await stranger.GetAsync("/api/agents", Cancel)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
