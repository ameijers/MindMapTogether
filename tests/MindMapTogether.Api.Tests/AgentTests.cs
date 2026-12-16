using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using MindMapTogether.Agents.Tests;
using MindMapTogether.Api.Agents;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Application;
using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Api.Tests;

/// <summary>Agents in the running API, with a fake model.</summary>
public sealed class AgentTests : IAsyncDisposable
{
    private readonly FakeChatModel _model = new();
    private readonly ApiFactory _factory;

    public AgentTests() => _factory = new ApiFactory { Models = _model }
        .With("AgentRuntime:Pause", "00:00:00.001")
        .With("AgentRuntime:PhasePause", "00:00:00.001")
        .With("AgentRuntime:Outcome:Pause", "00:00:00.001")
        .With("AgentRuntime:Outcome:MinNodes", "1");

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
        var joined = await bob.JoinAsync(mapId);
        joined.Writing.ShouldNotBeNull().MessageId.ShouldBe(start.MessageId);
        (joined.Team.Activity, joined.Team.Speaker?.Id).ShouldBe((TeamActivity.Working, "explorer"));

        mayFinish.SetResult();
        while (await bob.NextAsync() is not ChatMessageResponse)
        {
        }

        (await bob.JoinAsync(mapId)).Writing.ShouldBeNull();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (alice.Team.LastOrDefault()?.Activity != TeamActivity.Idle)
        {
            await Task.Delay(20, timeout.Token);
        }

        alice.Team.Select(team => team.Activity)
            .ShouldBe([TeamActivity.Waiting, TeamActivity.Working, TeamActivity.Idle]);
        (await bob.JoinAsync(mapId)).Team.Activity.ShouldBe(TeamActivity.Idle);
    }

    [Fact]
    public async Task Everybody_hears_when_the_owner_switches_the_internet_on()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        (await bob.JoinAsync(mapId)).Settings.WebResearchEnabled.ShouldBeFalse();
        using var owner = _factory.ClientOf("alice");
        using var editor = _factory.ClientOf("bob");

        (await SwitchAsync(editor, true)).ShouldBe(HttpStatusCode.Forbidden);
        await bob.ShouldHaveNoEventsAsync();

        (await SwitchAsync(owner, true)).ShouldBe(HttpStatusCode.OK);
        (await bob.NextAsync<MapSettingsResponse>()).WebResearchEnabled.ShouldBeTrue();
        var notice = await bob.NextAsync<ChatMessageResponse>();
        notice.Kind.ShouldBe(MessageKind.System);
        notice.Content.ShouldContain("can leave the EU");

        (await SwitchAsync(owner, true)).ShouldBe(HttpStatusCode.OK);
        await bob.ShouldHaveNoEventsAsync();
        (await bob.JoinAsync(mapId)).Settings.WebResearchEnabled.ShouldBeTrue();

        (await SwitchAsync(owner, false)).ShouldBe(HttpStatusCode.OK);
        (await bob.NextAsync<MapSettingsResponse>()).WebResearchEnabled.ShouldBeFalse();

        async Task<HttpStatusCode> SwitchAsync(HttpClient client, bool isOn)
        {
            using var response = await client.PatchAsJsonAsync(
                $"/api/maps/{mapId}", new { webResearchEnabled = isOn }, Cancel);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task New_map_waits_until_people_let_the_agents_start()
    {
        _model.Script(
            "facilitator",
            Use(("ask_humans", new { questions = new[] { new { question = "Who is it for?" } } })),
            Text("Welcome!"));
        _model.Script("explorer", Text("Two more angles."));
        using var client = _factory.ClientOf("alice");

        var created = await client.PostAsJsonAsync("/api/maps", new { title = "Lunch club" }, Cancel);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Nobody starts by themselves: people put their own ideas on the map first.
        await Task.Delay(500, Cancel);
        (await client.GetStringAsync($"{created.Headers.Location}/messages", Cancel)).ShouldBe("[]");
        _model.Calls.ShouldBeEmpty();

        using var stranger = _factory.ClientOf("bob");
        using var refused = await stranger.PostAsync($"{created.Headers.Location}/agents/start", null, Cancel);
        refused.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var started = await client.PostAsync($"{created.Headers.Location}/agents/start", null, Cancel);
        started.StatusCode.ShouldBe(HttpStatusCode.Accepted);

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
    public async Task Change_of_phase_lets_the_lead_agent_start()
    {
        _model.Script("critic", Text("One risk worries me."));
        var mapId = _factory.AddMap(members: ("alice", MapRole.Owner));
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await alice.JoinAsync(mapId);

        await alice.SubmitAsync(mapId, "c1", new SetPhasePayload(Phase.Challenge));

        (await alice.NextAsync<OperationResponse>()).Changes.Phase.ShouldBe(Phase.Challenge);
        (await alice.NextAsync<ChatMessageResponse>()).Author.Id.ShouldBe("facilitator");
        object next = await alice.NextAsync<ChatMessageDeltaResponse>();
        while (next is ChatMessageDeltaResponse)
        {
            next = await alice.NextAsync();
        }

        next.ShouldBeOfType<ChatMessageResponse>().Author.Id.ShouldBe("critic");
    }

    [Fact]
    public async Task People_hear_that_suggestions_were_dropped_with_a_deleted_node()
    {
        _model.Script(
            "structurer",
            Use(("set_priority", new { priorities = new[] { new { nodeId = "n2", priority = "High" } } })),
            Text("This matters most."));
        _model.Script("builder", Text("Nothing"), Text("Nothing"));
        var mapId = _factory.AddMap(members: ("alice", MapRole.Owner));
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await alice.JoinAsync(mapId);
        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Soup"));
        await alice.SubmitAsync(mapId, "c2", new SetPhasePayload(Phase.Converge));
        (await MessageAsync(alice)).Author.Id.ShouldBe("facilitator");
        (await MessageAsync(alice)).Author.Id.ShouldBe("structurer");

        await alice.SubmitAsync(mapId, "c3", new DeleteNodePayload("a"));

        var notice = await MessageAsync(alice);
        notice.Kind.ShouldBe(MessageKind.System);
        notice.Content.ShouldBe(
            "1 suggestion was dropped, because what it was about is no longer on the map.");

        static async Task<ChatMessageResponse> MessageAsync(HubClient client)
        {
            while (true)
            {
                if (await client.NextAsync() is ChatMessageResponse message)
                {
                    return message;
                }
            }
        }
    }

    [Fact]
    public async Task Change_on_the_map_brings_the_outcome_up_to_date()
    {
        _model.Script("builder", Use(("update_outcome", new { summary = "It is about soup." })));
        var mapId = _factory.AddMap(members: ("alice", MapRole.Owner));
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await alice.JoinAsync(mapId);

        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Soup"));

        (await alice.NextAsync<OperationResponse>()).Type.ShouldBe(OperationType.AddNode);
        var update = await alice.NextAsync<OperationResponse>();
        (update.Type, update.Actor.Id, update.Status)
            .ShouldBe((OperationType.UpdateOutcome, "builder", SuggestionStatus.Accepted));
        update.Changes.Outcome.ShouldNotBeNull().Summary.ShouldBe("It is about soup.");
    }

    [Fact]
    public async Task Web_app_gets_the_agents_that_can_be_used()
    {
        using var client = _factory.ClientOf("alice");
        var agents = await client.GetFromJsonAsync<List<AgentResponse>>("/api/agents", MapJson.CreateOptions(), Cancel);
        var explorer = agents.ShouldNotBeNull().Single(agent => agent.Id == "explorer");
        (explorer.Model, explorer.Thinking).ShouldBe(("reasoning-model", ThinkingLevel.Medium));
        explorer.Models.ShouldBe(["fast-model", "reasoning-model"]);
        agents.Select(agent => (agent.Id, agent.Name, agent.Color))
            .ShouldBe(
            [
                ("facilitator", "Facilitator", "blue"), ("builder", "Builder", "forest"),
                ("critic", "Critic", "cranberry"), ("explorer", "Explorer", "teal"),
                ("researcher", "Researcher", "purple"), ("structurer", "Structurer", "brass"),
            ]);

        await using var withoutModels = new ApiFactory();
        using var other = withoutModels.ClientOf("alice");
        (await other.GetStringAsync("/api/agents", Cancel)).ShouldBe("[]");

        using var stranger = _factory.ClientOf(null);
        (await stranger.GetAsync("/api/agents", Cancel)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
