using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Application;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Tests;

public sealed class MapHubTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] Selection = ["root"];

    // Unique per test, because the rate limits count per person.
    private readonly string _alice = $"alice-{Guid.NewGuid():N}";
    private readonly string _bob = $"bob-{Guid.NewGuid():N}";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Change_reaches_everybody_on_the_map_with_its_result()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await using var bob = await JoinedAsync(_bob, mapId);
        (await alice.NextAsync<PresenceResponse>()).UserId.ShouldBe(_bob);

        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Idea"));

        foreach (var client in new[] { alice, bob })
        {
            var operation = await client.NextAsync<OperationResponse>();
            operation.Seq.ShouldBe(1);
            operation.ClientOpId.ShouldBe("c1");
            operation.Type.ShouldBe(OperationType.AddNode);
            operation.Actor.Id.ShouldBe(_alice);
            operation.Actor.DisplayName.ShouldBe($"Name of {_alice}");
            operation.Changes.Nodes.ShouldHaveSingleItem().Label.ShouldBe("Idea");
        }
    }

    [Fact]
    public async Task Undo_shows_the_restored_item_but_not_the_internal_original()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Old"));
        await alice.NextAsync<OperationResponse>();
        await alice.SubmitAsync(mapId, "c2", new UpdateNodePayload("a", "New"));
        var update = await alice.NextAsync<OperationResponse>();

        await alice.SubmitAsync(mapId, "c3", new UndoPayload(update.Id));

        var undo = await alice.NextAsync<OperationResponse>();
        undo.Changes.Nodes.ShouldHaveSingleItem().Label.ShouldBe("Old");
        undo.Payload.ShouldBeOfType<UndoPayload>().Original.ShouldBeNull();
    }

    [Fact]
    public async Task Rejection_only_goes_to_the_sender()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await using var bob = await JoinedAsync(_bob, mapId);
        await alice.NextAsync<PresenceResponse>();

        await bob.SubmitAsync(mapId, "c1", new DeleteNodePayload("root"));

        var rejection = await bob.NextAsync<OperationRejectedResponse>();
        rejection.ClientOpId.ShouldBe("c1");
        rejection.Reason.ShouldBe(RejectionReason.RootNodeProtected);
        await alice.ShouldHaveNoEventsAsync();
    }

    [Fact]
    public async Task Resent_change_is_only_confirmed_to_the_sender()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await using var bob = await JoinedAsync(_bob, mapId);
        await alice.NextAsync<PresenceResponse>();
        var payload = new AddNodePayload("a", "root", "Idea");

        await bob.SubmitAsync(mapId, "c1", payload);
        await bob.SubmitAsync(mapId, "c1", payload);

        (await bob.NextAsync<OperationResponse>()).Id.ShouldBe((await bob.NextAsync<OperationResponse>()).Id);
        await alice.NextAsync<OperationResponse>();
        await alice.ShouldHaveNoEventsAsync();
    }

    [Fact]
    public async Task Payload_that_is_not_an_operation_is_rejected()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);

        object?[] invalid =
        [
            new { kind = "DropEverything" },
            new { nodeId = "a" },
            new { kind = "AddNode", nodeId = "a" },
            new { kind = "AddNode", nodeId = "a", parentId = "root", label = (string?)null },
            "text",
            null,
        ];

        foreach (var payload in invalid)
        {
            await alice.Connection.InvokeAsync(nameof(MapHub.SubmitOperation), mapId, "c1", 0L, payload, Cancel);
            (await alice.NextAsync<OperationRejectedResponse>()).Reason.ShouldBe(RejectionReason.InvalidPayload);
        }
    }

    [Fact]
    public async Task Kind_does_not_have_to_come_first()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);

        await alice.Connection.InvokeAsync(
            nameof(MapHub.SubmitOperation), mapId, "c1", 0L,
            new { nodeId = "a", parentId = "root", label = "Idea", kind = "AddNode" }, Cancel);

        (await alice.NextAsync<OperationResponse>()).Type.ShouldBe(OperationType.AddNode);
    }

    [Fact]
    public async Task Viewer_can_chat_but_not_change_the_map()
    {
        var viewer = $"viewer-{Guid.NewGuid():N}";
        var mapId = factory.AddMap(members: [(_alice, MapRole.Owner), (viewer, MapRole.Viewer)]);
        await using var client = await JoinedAsync(viewer, mapId);

        await client.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "Idea"));
        (await client.NextAsync<OperationRejectedResponse>()).Reason.ShouldBe(RejectionReason.Forbidden);

        (await client.ChatAsync(mapId, "m1", "Hello")).Content.ShouldBe("Hello");
        await client.NextAsync<ChatMessageResponse>();
    }

    [Fact]
    public async Task Stranger_and_other_tenant_cannot_join()
    {
        var mapId = SharedMap();
        var foreignMapId = factory.AddMap(TestTokens.OtherTenantId, (_alice, MapRole.Owner));
        await using var stranger = await HubClient.ConnectAsync(factory.HubOf($"stranger-{Guid.NewGuid():N}"));
        await using var alice = await HubClient.ConnectAsync(factory.HubOf(_alice));

        (await Should.ThrowAsync<HubException>(() => stranger.JoinAsync(mapId)))
            .Message.ShouldContain("does not exist");
        (await Should.ThrowAsync<HubException>(() => alice.JoinAsync(foreignMapId)))
            .Message.ShouldContain("does not exist");
    }

    [Fact]
    public async Task Nothing_can_be_sent_to_a_map_without_joining_it()
    {
        var mapId = SharedMap();
        await using var alice = await HubClient.ConnectAsync(factory.HubOf(_alice));

        await Should.ThrowAsync<HubException>(
            () => alice.SubmitAsync(mapId, "c1", new AddNodePayload("a", "root", "A")));
        await Should.ThrowAsync<HubException>(() => alice.ChatAsync(mapId, "m1", "Hello"));
        await Should.ThrowAsync<HubException>(
            () => alice.Connection.InvokeAsync(nameof(MapHub.Typing), mapId, true, Cancel));
    }

    [Fact]
    public async Task Chat_message_is_stored_and_reaches_everybody_once()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await using var bob = await JoinedAsync(_bob, mapId);
        await alice.NextAsync<PresenceResponse>();

        var sent = await bob.ChatAsync(mapId, "m1", "Hello");
        var again = await bob.ChatAsync(mapId, "m1", "Hello");

        again.Id.ShouldBe(sent.Id);
        var received = await alice.NextAsync<ChatMessageResponse>();
        received.Id.ShouldBe(sent.Id);
        received.Author.Id.ShouldBe(_bob);
        received.ClientMessageId.ShouldBe("m1");
        await alice.ShouldHaveNoEventsAsync();

        using var client = factory.ClientOf(_alice);
        var stored = await client.GetFromJsonAsync<List<ChatMessageResponse>>(
            $"/api/maps/{mapId}/messages", MapJson.CreateOptions(), Cancel);
        stored!.Select(message => message.Content).ShouldBe(["Hello"]);
    }

    [Fact]
    public async Task Others_see_who_is_there_and_what_they_do()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        var bob = await HubClient.ConnectAsync(factory.HubOf(_bob));
        var joined = await bob.JoinAsync(mapId);

        joined.MyRole.ShouldBe(MapRole.Editor);
        joined.Present.ShouldHaveSingleItem().UserId.ShouldBe(_alice);
        var arrival = await alice.NextAsync<PresenceResponse>();
        arrival.IsOnline.ShouldBeTrue();
        arrival.PresenceId.ShouldBe(joined.PresenceId);

        await bob.Connection.InvokeAsync(nameof(MapHub.Typing), mapId, true, Cancel);
        (await alice.NextAsync<PresenceResponse>()).IsTyping.ShouldBeTrue();

        await bob.Connection.InvokeAsync(
            nameof(MapHub.UpdatePresence), mapId, new Position(1, 2), Selection, Cancel);
        var moved = await alice.NextAsync<PresenceResponse>();
        moved.Cursor.ShouldBe(new Position(1, 2));
        moved.SelectedNodeIds.ShouldBe(["root"]);
        moved.IsTyping.ShouldBeTrue();

        await bob.DisposeAsync();
        var gone = await alice.NextAsync<PresenceResponse>();
        gone.IsOnline.ShouldBeFalse();
        gone.PresenceId.ShouldBe(joined.PresenceId);
    }

    [Fact]
    public async Task Joining_another_map_leaves_the_first()
    {
        var first = SharedMap();
        var second = SharedMap();
        await using var alice = await JoinedAsync(_alice, first);
        await using var bob = await JoinedAsync(_bob, first);
        (await alice.NextAsync<PresenceResponse>()).IsOnline.ShouldBeTrue();

        await bob.JoinAsync(second);
        (await alice.NextAsync<PresenceResponse>()).IsOnline.ShouldBeFalse();

        await alice.SubmitAsync(first, "c1", new AddNodePayload("a", "root", "Idea"));
        await alice.NextAsync<OperationResponse>();
        await bob.ShouldHaveNoEventsAsync();
    }

    [Fact]
    public async Task Missed_operations_can_be_requested()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        for (var i = 1; i <= 3; i++)
        {
            await alice.SubmitAsync(mapId, $"c{i}", new AddNodePayload($"n{i}", "root", $"Node {i}"));
        }

        using var client = factory.ClientOf(_bob);
        var page = await client.GetFromJsonAsync<OperationPageResponse>(
            $"/api/maps/{mapId}/operations?since=1", MapJson.CreateOptions(), Cancel);

        page!.Operations.Select(operation => operation.Seq).ShouldBe([2, 3]);
        (await alice.JoinAsync(mapId)).Version.ShouldBe(3);
    }

    [Fact]
    public async Task The_log_has_what_changed_items_were_before_but_live_updates_do_not()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);
        await alice.SubmitAsync(mapId, "c1", new AddNodePayload("n", "root", "First"));
        await alice.SubmitAsync(mapId, "c2", new UpdateNodePayload("n", "Second"));
        (await alice.NextAsync<OperationResponse>()).Before.ShouldBeNull();

        using var client = factory.ClientOf(_bob);
        var page = await client.GetFromJsonAsync<OperationPageResponse>(
            $"/api/maps/{mapId}/operations?since=0", MapJson.CreateOptions(), Cancel);

        var (added, renamed) = (page!.Operations[0], page.Operations[1]);
        added.Before.ShouldNotBeNull().Nodes.ShouldBeEmpty();
        renamed.Before.ShouldNotBeNull().Nodes.ShouldHaveSingleItem().Label.ShouldBe("First");
        renamed.Changes.Nodes.ShouldHaveSingleItem().Label.ShouldBe("Second");
    }

    [Fact]
    public async Task Team_cannot_work_without_models()
    {
        var mapId = SharedMap();
        await using var alice = await JoinedAsync(_alice, mapId);

        (await Should.ThrowAsync<HubException>(
                () => alice.Connection.InvokeAsync(nameof(MapHub.StartRun), mapId, new { rounds = 1, budget = 1 }, Cancel)))
            .Message.ShouldContain("no models are connected");
    }

    [Fact]
    public async Task Changes_and_presence_are_limited_per_person()
    {
        // Connecting and joining count as well.
        await using var limited = new ApiFactory()
            .With("RateLimits:ChangesPerMinute", "4")
            .With("RateLimits:PresenceUpdatesPerMinute", "2");
        var mapId = limited.AddMap(members: [("alice", MapRole.Owner), ("bob", MapRole.Editor)]);
        await using var alice = await HubClient.ConnectAsync(limited.HubOf("alice"));
        await alice.JoinAsync(mapId);
        await alice.ChatAsync(mapId, "m1", "One");
        await alice.ChatAsync(mapId, "m2", "Two");

        (await Should.ThrowAsync<HubException>(() => alice.ChatAsync(mapId, "m3", "Three")))
            .Message.ShouldContain("Too many requests");

        await alice.Connection.InvokeAsync(nameof(MapHub.Typing), mapId, true, Cancel);
        await alice.Connection.InvokeAsync(nameof(MapHub.Typing), mapId, false, Cancel);
        await Should.ThrowAsync<HubException>(
            () => alice.Connection.InvokeAsync(nameof(MapHub.Typing), mapId, true, Cancel));

        await using var bob = await HubClient.ConnectAsync(limited.HubOf("bob"));
        await bob.JoinAsync(mapId);
        await bob.ChatAsync(mapId, "m1", "Still fine");
    }

    private string SharedMap() =>
        factory.AddMap(members: [(_alice, MapRole.Owner), (_bob, MapRole.Editor)]);

    private async Task<HubClient> JoinedAsync(string userId, string mapId)
    {
        var client = await HubClient.ConnectAsync(factory.HubOf(userId));
        await client.JoinAsync(mapId);
        return client;
    }
}
