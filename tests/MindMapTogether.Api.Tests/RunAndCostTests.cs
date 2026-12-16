using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Options;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tests;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Application;
using MindMapTogether.Application.Cost;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Api.Tests;

/// <summary>"Let the team work", budgets and usage in the running API, with a fake model.</summary>
public sealed class RunAndCostTests : IAsyncDisposable
{
    private readonly FakeChatModel _model = new();
    private readonly ApiFactory _factory;

    public RunAndCostTests() => _factory = new ApiFactory { Models = _model }
        .With("AgentRuntime:Pause", "00:00:00.001");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Everybody_follows_a_run_and_can_read_afterwards_what_was_done()
    {
        _model.Script(Planner, Plan(("explorer", "Ideas")));
        _model.Script(
            "explorer",
            Use(("propose_nodes", new { nodes = new[] { new { parentId = "n1", label = "Soup day", type = "Idea" } } })),
            Text("Soup."));
        _model.Script(FakeChatModel.Checkpoint, Ending("Soup is the direction."));
        var mapId = _factory.AddMap(
            members: [("alice", MapRole.Owner), ("bob", MapRole.Editor), ("victor", MapRole.Viewer)]);
        await using var victor = await HubClient.ConnectAsync(_factory.HubOf("victor"));
        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        var joined = await victor.JoinAsync(mapId);
        joined.Run.ShouldBeNull();
        joined.Usage.ShouldBe(new UsageResponse(mapId, 0, "EUR"));
        (joined.Settings.RunBudget, joined.Settings.MapBudget).ShouldBe((1m, 10m));
        await bob.JoinAsync(mapId);

        (await Should.ThrowAsync<HubException>(() => StartAsync(victor, mapId))).Message.ShouldContain("does not allow");
        var started = await StartAsync(bob, mapId);
        (started.Status, started.RoundsRequested, started.StartedBy).ShouldBe((RunStatus.Running, 1, "bob"));

        ChatMessageResponse? ending = null;
        while (ending is null)
        {
            ending = await victor.NextAsync() is ChatMessageResponse { Kind: MessageKind.Checkpoint } message ? message : null;
        }

        ending.Content.ShouldBe("Soup is the direction.");
        ending.Checkpoint.ShouldNotBeNull().Counts.Nodes.ShouldBe(1);
        await UntilAsync(() => victor.Runs.Any(run => run.Status == RunStatus.Completed) && !victor.Usage.IsEmpty);

        using var client = _factory.ClientOf("victor");
        var runs = await GetAsync<List<RunResponse>>(client, $"/api/maps/{mapId}/runs");
        var run = runs.ShouldHaveSingleItem();
        (run.Id, run.EndReason).ShouldBe((started.Id, RunEndReason.RoundsDone));
        run.Rounds.ShouldHaveSingleItem().Turns.ShouldHaveSingleItem().Text.ShouldBe("Soup.");

        var usage = await GetAsync<CostOverview>(client, $"/api/maps/{mapId}/usage");
        usage.Total.ShouldBe(run.CostSoFar);
        usage.Items.Select(item => item.Agent).ShouldBe(["explorer", "facilitator"], ignoreOrder: true);
        (await GetAsync<CostOverview>(client, "/api/me/usage")).Total.ShouldBe(0);
        using var starter = _factory.ClientOf("bob");
        (await GetAsync<CostOverview>(starter, "/api/me/usage")).Total.ShouldBe(run.CostSoFar);
    }

    [Fact]
    public async Task Whoever_opens_the_map_sees_the_run_and_an_editor_can_stop_it()
    {
        _model.Script(Planner, async (_, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return [];
        });
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await alice.JoinAsync(mapId);
        var started = await StartAsync(alice, mapId);

        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        (await bob.JoinAsync(mapId)).Run.ShouldNotBeNull().Id.ShouldBe(started.Id);
        await bob.Connection.InvokeAsync(nameof(MapHub.StopRun), mapId, Cancel);

        await UntilAsync(() => alice.Runs.Any(run => run.EndReason == RunEndReason.StoppedByPerson));
        (await Should.ThrowAsync<HubException>(() => bob.Connection.InvokeAsync(nameof(MapHub.StopRun), mapId, Cancel)))
            .Message.ShouldContain("not working");
    }

    [Fact]
    public async Task Nobody_from_outside_can_see_runs_or_costs()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner)]);
        foreach (var client in new[] { _factory.ClientOf("stranger"), _factory.ClientOf("alice", TestTokens.OtherTenantId) })
        {
            foreach (var address in new[] { "usage", "runs", "runs/estimate?rounds=3" })
            {
                using var response = await client.GetAsync($"/api/maps/{mapId}/{address}", Cancel);
                response.StatusCode.ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
            }

            client.Dispose();
        }
    }

    [Fact]
    public async Task Estimate_is_there_before_the_start()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner)]);
        using var client = _factory.ClientOf("alice");

        var estimate = await GetAsync<RunEstimate>(client, $"/api/maps/{mapId}/runs/estimate?rounds=3");

        estimate.High.ShouldBeGreaterThan(estimate.Low);
        estimate.Currency.ShouldBe("EUR");
        using var wrong = await client.GetAsync($"/api/maps/{mapId}/runs/estimate?rounds=99", Cancel);
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_the_owner_chooses_how_far_the_agents_go_and_everybody_hears_it()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        await bob.JoinAsync(mapId);
        using var owner = _factory.ClientOf("alice");
        using var editor = _factory.ClientOf("bob");

        (await ChangeAsync(editor, "Deep")).ShouldBe(HttpStatusCode.Forbidden);
        (await ChangeAsync(owner, "Everything")).ShouldBe(HttpStatusCode.BadRequest);
        (await ChangeAsync(owner, "Deep")).ShouldBe(HttpStatusCode.OK);

        (await bob.NextAsync<MapSettingsResponse>()).Reach.ShouldBe(AgentReach.Deep);
        (await bob.NextAsync<ChatMessageResponse>()).Content.ShouldContain("changed how far the agents go to Deep");
        await bob.ShouldHaveNoEventsAsync();

        async Task<HttpStatusCode> ChangeAsync(HttpClient client, string reach)
        {
            using var response = await client.PatchAsJsonAsync($"/api/maps/{mapId}", new { reach }, Cancel);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task Editors_write_the_brief_and_only_the_owner_chooses_models_that_exist()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var alice = await HubClient.ConnectAsync(_factory.HubOf("alice"));
        await alice.JoinAsync(mapId);
        using var owner = _factory.ClientOf("alice");
        using var editor = _factory.ClientOf("bob");

        (await ChangeAsync(editor, new { brief = "About 40 guests." })).ShouldBe(HttpStatusCode.OK);
        (await alice.NextAsync<MapSettingsResponse>()).Brief.ShouldBe("About 40 guests.");

        var choice = new[] { new { agentId = "critic", deployment = "fast-model", thinking = "High" } };
        (await ChangeAsync(editor, new { agentModels = choice })).ShouldBe(HttpStatusCode.Forbidden);
        (await ChangeAsync(owner, new { agentModels = new[] { new { agentId = "critic", deployment = "gpt-other", thinking = "High" } } }))
            .ShouldBe(HttpStatusCode.BadRequest);
        (await ChangeAsync(owner, new { agentModels = choice })).ShouldBe(HttpStatusCode.OK);

        (await alice.NextAsync<MapSettingsResponse>()).AgentModels
            .ShouldBe([new AgentModelChoice("critic", "fast-model", ThinkingLevel.High)]);
        (await alice.NextAsync<ChatMessageResponse>()).Content.ShouldContain("changed which models the agents use");
        await alice.ShouldHaveNoEventsAsync();

        async Task<HttpStatusCode> ChangeAsync(HttpClient client, object change)
        {
            using var response = await client.PatchAsJsonAsync($"/api/maps/{mapId}", change, Cancel);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task Everybody_hears_when_the_owner_changes_a_budget()
    {
        var mapId = _factory.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var bob = await HubClient.ConnectAsync(_factory.HubOf("bob"));
        await bob.JoinAsync(mapId);
        using var owner = _factory.ClientOf("alice");
        using var editor = _factory.ClientOf("bob");

        (await ChangeAsync(editor)).ShouldBe(HttpStatusCode.Forbidden);
        (await ChangeAsync(owner)).ShouldBe(HttpStatusCode.OK);

        var settings = await bob.NextAsync<MapSettingsResponse>();
        settings.AgentModels.ShouldBeEmpty();
        IReadOnlyList<AgentModelChoice> none = [];
        (settings with { AgentModels = none }).ShouldBe(new MapSettingsResponse(
            mapId, false, 1m, 25m, MapLayout.Balanced, SuggestRelations: true, AgentReach.Thorough, Brief: "", none));
        (await bob.NextAsync<ChatMessageResponse>()).Content
            .ShouldContain("changed the budget of this map from €10.00 to €25.00.");
        await bob.ShouldHaveNoEventsAsync();

        async Task<HttpStatusCode> ChangeAsync(HttpClient client)
        {
            using var response = await client.PatchAsJsonAsync($"/api/maps/{mapId}", new { mapBudget = 25 }, Cancel);
            return response.StatusCode;
        }
    }

    [Theory]
    [InlineData("Cost:Prices:reasoning-model:Output", "0")]
    [InlineData("Agents:Critic:Deployment", "new-model")]
    [InlineData("Cost:InternetSearches", "0")]
    [InlineData("Cost:UserMonthBudget", "-1")]
    public async Task App_does_not_start_when_something_has_no_price(string setting, string value)
    {
        await using var factory = new ApiFactory().With(setting, value);

        Should.Throw<OptionsValidationException>(() => factory.ClientOf("alice")).Message.ShouldContain("Cost");
    }

    private static Task<RunResponse> StartAsync(HubClient client, string mapId) =>
        client.Connection.InvokeAsync<RunResponse>(nameof(MapHub.StartRun), mapId, new { rounds = 1, budget = 0.5 }, Cancel);

    private static async Task<T> GetAsync<T>(HttpClient client, string address)
        where T : class =>
        (await client.GetFromJsonAsync<T>(address, MapJson.CreateOptions(), Cancel)).ShouldNotBeNull();

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
