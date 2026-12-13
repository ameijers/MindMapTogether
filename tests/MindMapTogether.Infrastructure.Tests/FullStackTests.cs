using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.Tests;
using MindMapTogether.Application;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>From a request to the database and back, put together as in the real application.</summary>
public sealed class FullStackTests(CosmosFixture cosmos)
{
    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Map_chat_and_changes_survive_a_restart_of_the_api()
    {
        // The tenant is fixed by the sign-in settings, so here the user is what is unique.
        var user = Guid.NewGuid().ToString();
        string mapId;

        await using (var first = StartApi())
        {
            using var client = first.ClientOf(user);
            using var created = await client.PostAsJsonAsync("/api/maps", new { title = "Launch" }, Cancel);
            created.StatusCode.ShouldBe(HttpStatusCode.Created);
            mapId = (await created.Content.ReadFromJsonAsync<MapResponse>(Json, Cancel))!.Id;

            await using var hub = await HubClient.ConnectAsync(first.HubOf(user));
            await hub.JoinAsync(mapId);
            var rootId = (await SnapshotAsync(client, mapId)).RootNodeId;
            await hub.SubmitAsync(mapId, "c1", new AddNodePayload("a", rootId, "Idea"));
            (await hub.NextAsync<OperationResponse>()).Seq.ShouldBe(1);
            await hub.ChatAsync(mapId, "m1", "Hello");
        }

        await using var second = StartApi();
        using var later = second.ClientOf(user);

        (await SnapshotAsync(later, mapId)).Nodes.Select(node => node.Label)
            .ShouldBe(["Launch", "Idea"], ignoreOrder: true);
        (await GetAsync<List<ChatMessageResponse>>(later, $"/api/maps/{mapId}/messages"))
            .ShouldHaveSingleItem().Content.ShouldBe("Hello");
        (await GetAsync<List<MapResponse>>(later, "/api/maps")).ShouldHaveSingleItem().Version.ShouldBe(1);

        using var deleted = await later.DeleteAsync(new Uri($"/api/maps/{mapId}", UriKind.Relative), Cancel);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetAsync<List<MapResponse>>(later, "/api/maps")).ShouldBeEmpty();
    }

    private ApiFactory StartApi() => new ApiFactory { UsesDatabase = true }
        .With("ConnectionStrings:cosmos", cosmos.ConnectionString)
        .With("Cosmos:Database", cosmos.Database);

    private static Task<SnapshotResponse> SnapshotAsync(HttpClient client, string mapId) =>
        GetAsync<SnapshotResponse>(client, $"/api/maps/{mapId}/snapshot");

    private static async Task<T> GetAsync<T>(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<T>(path, Json, Cancel))!;
}
