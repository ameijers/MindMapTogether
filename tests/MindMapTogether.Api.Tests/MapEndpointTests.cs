using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Tests;

public sealed class MapEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_map_can_be_read_listed_and_opened()
    {
        using var alice = factory.ClientOf(NewUser());

        using var created = await alice.PostAsJsonAsync(
            "/api/maps", new { title = "Launch", goal = "A plan", outcomeType = "Plan" }, Cancel);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var map = await ReadAsync<MapResponse>(created);
        created.Headers.Location!.ToString().ShouldBe($"/api/maps/{map.Id}");
        map.MyRole.ShouldBe(MapRole.Owner);
        map.OutcomeType.ShouldBe(OutcomeType.Plan);

        (await GetAsync<MapResponse>(alice, $"/api/maps/{map.Id}")).Title.ShouldBe("Launch");
        (await GetAsync<List<MapResponse>>(alice, "/api/maps")).Select(item => item.Id).ShouldBe([map.Id]);

        var snapshot = await GetAsync<SnapshotResponse>(alice, $"/api/maps/{map.Id}/snapshot");
        snapshot.Version.ShouldBe(0);
        var root = snapshot.Nodes.ShouldHaveSingleItem();
        root.Id.ShouldBe(snapshot.RootNodeId);
        root.Label.ShouldBe("Launch");

        var operations = await GetAsync<OperationPageResponse>(alice, $"/api/maps/{map.Id}/operations?since=0");
        operations.Operations.ShouldBeEmpty();
        operations.HasMore.ShouldBeFalse();
        (await GetAsync<List<ChatMessageResponse>>(alice, $"/api/maps/{map.Id}/messages")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Owner_can_change_and_delete_a_map()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        using var owner = factory.ClientOf(user);

        using var patched = await owner.PatchAsJsonAsync($"/api/maps/{mapId}", new { goal = "New goal" }, Cancel);
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        var map = await ReadAsync<MapResponse>(patched);
        map.Goal.ShouldBe("New goal");
        map.Title.ShouldBe("Shared map");

        (await StatusAsync(owner, HttpMethod.Delete, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NoContent);
        (await StatusAsync(owner, HttpMethod.Get, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Owner_finds_a_deleted_map_and_brings_it_back()
    {
        var user = NewUser();
        var editor = NewUser();
        var mapId = factory.AddMap(members: [(user, MapRole.Owner), (editor, MapRole.Editor)]);
        using var owner = factory.ClientOf(user);
        using var other = factory.ClientOf(editor);
        (await StatusAsync(owner, HttpMethod.Delete, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NoContent);

        var deleted = (await GetAsync<List<DeletedMapResponse>>(owner, "/api/maps/deleted")).ShouldHaveSingleItem();
        deleted.Map.Id.ShouldBe(mapId);
        (await GetAsync<List<DeletedMapResponse>>(other, "/api/maps/deleted")).ShouldBeEmpty();
        (await StatusAsync(other, HttpMethod.Post, $"/api/maps/{mapId}/restore")).ShouldBe(HttpStatusCode.NotFound);

        (await StatusAsync(owner, HttpMethod.Post, $"/api/maps/{mapId}/restore")).ShouldBe(HttpStatusCode.OK);
        (await GetAsync<MapResponse>(other, $"/api/maps/{mapId}")).MyRole.ShouldBe(MapRole.Editor);
        (await GetAsync<List<DeletedMapResponse>>(owner, "/api/maps/deleted")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Editor_changes_the_layout_of_the_map()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: [(NewUser(), MapRole.Owner), (user, MapRole.Editor)]);
        using var editor = factory.ClientOf(user);

        using var patched = await editor.PatchAsJsonAsync($"/api/maps/{mapId}", new { layout = "Radial" }, Cancel);
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync<MapResponse>(patched)).Settings.Layout.ShouldBe(MapLayout.Radial);

        using var wrong = await editor.PatchAsJsonAsync($"/api/maps/{mapId}", new { layout = "Sideways" }, Cancel);
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_editors_ask_for_a_relation_and_only_about_nodes_on_the_map()
    {
        var (editorId, viewerId) = (NewUser(), NewUser());
        var mapId = factory.AddMap(members: [(NewUser(), MapRole.Owner), (editorId, MapRole.Editor), (viewerId, MapRole.Viewer)]);
        using var editor = factory.ClientOf(editorId);
        using var viewer = factory.ClientOf(viewerId);
        var elsewhere = factory.AddMap(TestTokens.OtherTenantId, (editorId, MapRole.Owner));
        var path = $"/api/maps/{mapId}/relation-suggestion";
        var request = new RelationSuggestionRequest("root", "nowhere");

        using var asViewer = await viewer.PostAsJsonAsync(path, request, Cancel);
        asViewer.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var asStranger = await editor.PostAsJsonAsync(
            $"/api/maps/{elsewhere}/relation-suggestion", request, Cancel);
        asStranger.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var wrong = await editor.PostAsJsonAsync(path, request, Cancel);
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(MapRole.Editor)]
    [InlineData(MapRole.Viewer)]
    public async Task Others_on_the_map_can_read_it_but_not_manage_it(MapRole role)
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: [("owner", MapRole.Owner), (user, role)]);
        using var client = factory.ClientOf(user);

        (await GetAsync<MapResponse>(client, $"/api/maps/{mapId}")).MyRole.ShouldBe(role);
        (await StatusAsync(client, HttpMethod.Get, $"/api/maps/{mapId}/snapshot")).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(client, HttpMethod.Delete, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.Forbidden);
        using var patched = await client.PatchAsJsonAsync($"/api/maps/{mapId}", new { title = "Mine" }, Cancel);
        patched.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Stranger_gets_the_same_answer_as_for_a_map_that_does_not_exist()
    {
        var mapId = factory.AddMap(members: ("owner", MapRole.Owner));
        using var client = factory.ClientOf("stranger");

        foreach (var path in new[] { "", "/snapshot", "/operations?since=0", "/messages" })
        {
            var real = await BodyAsync(client, $"/api/maps/{mapId}{path}");
            var missing = await BodyAsync(client, $"/api/maps/{Guid.NewGuid()}{path}");
            real.ShouldBe(missing);
            real.ShouldContain("404");
        }

        (await StatusAsync(client, HttpMethod.Delete, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Map_of_another_tenant_does_not_exist_even_for_the_same_user_id()
    {
        var user = NewUser();
        var mapId = factory.AddMap(TestTokens.OtherTenantId, (user, MapRole.Owner));
        using var client = factory.ClientOf(user);

        (await StatusAsync(client, HttpMethod.Get, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(client, HttpMethod.Delete, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync<List<MapResponse>>(client, "/api/maps")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{ "title": "" }""")]
    [InlineData("""{ "title": null }""")]
    [InlineData("""{ "goal": "No title" }""")]
    [InlineData("""{ "title": "Map", "outcomeType": "Nonsense" }""")]
    [InlineData("""{ "title": "Map", "outcomeType": 1 }""")]
    [InlineData("""{ "title": """)]
    public async Task Invalid_request_gives_a_problem_and_creates_nothing(string body)
    {
        using var alice = factory.ClientOf(NewUser());
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await alice.PostAsync(new Uri("/api/maps", UriKind.Relative), content, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await GetAsync<List<MapResponse>>(alice, "/api/maps")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("operations?since=-1")]
    [InlineData("operations")]
    [InlineData("messages?count=0")]
    [InlineData("messages?count=101")]
    public async Task Invalid_query_is_refused(string path)
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        using var client = factory.ClientOf(user);

        (await StatusAsync(client, HttpMethod.Get, $"/api/maps/{mapId}/{path}")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tenant_in_a_request_is_ignored_and_never_in_an_answer()
    {
        var user = NewUser();
        using var alice = factory.ClientOf(user);

        using var created = await alice.PostAsJsonAsync(
            "/api/maps",
            new { title = "Map", tenantId = TestTokens.OtherTenantId, ownerId = "bob", version = 99 }, Cancel);

        var body = await created.Content.ReadAsStringAsync(Cancel);
        body.ShouldNotContain("tenantId");
        body.ShouldNotContain(TestTokens.OtherTenantId);
        var map = JsonSerializer.Deserialize<MapResponse>(body, Json)!;
        map.Version.ShouldBe(0);
        var stored = (await factory.Store.GetAsync(TestTokens.TenantId, map.Id, Cancel)).ShouldNotBeNull();
        stored.OwnerId.ShouldBe(user);
    }

    [Fact]
    public async Task One_person_cannot_use_up_the_limit_of_another()
    {
        await using var limited = new ApiFactory().With("RateLimits:RequestsPerMinute", "3");
        using var alice = limited.ClientOf("alice");
        using var bob = limited.ClientOf("bob");

        for (var i = 0; i < 3; i++)
        {
            (await StatusAsync(alice, HttpMethod.Get, "/api/maps")).ShouldBe(HttpStatusCode.OK);
        }

        using var refused = await alice.GetAsync(new Uri("/api/maps", UriKind.Relative), Cancel);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull();
        (await StatusAsync(bob, HttpMethod.Get, "/api/maps")).ShouldBe(HttpStatusCode.OK);
    }

    private static string NewUser() => Guid.NewGuid().ToString();

    private static async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancel);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync<T>(response);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json, Cancel))!;

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        using var response = await client.SendAsync(request, Cancel);
        return response.StatusCode;
    }

    private static async Task<string> BodyAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancel);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        return $"{body.RootElement.GetProperty("status")} {body.RootElement.GetProperty("detail")}";
    }
}
