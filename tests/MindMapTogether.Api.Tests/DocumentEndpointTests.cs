using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MindMapTogether.Agents.Tests;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Api.Tests;

public sealed class DocumentEndpointTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();

    private readonly FakeChatModel _model = new();
    private readonly ApiFactory _factory;
    private readonly string _documents;
    private readonly string _mapId;

    public DocumentEndpointTests()
    {
        _factory = new ApiFactory { Models = _model }
            .With("AgentRuntime:Pause", "00:00:00.001")
            .With("Documents:MaxFileMegabytes", "1");
        _mapId = _factory.AddMap(
            members: [("alice", MapRole.Owner), ("bob", MapRole.Editor), ("victor", MapRole.Viewer)]);
        _documents = $"/api/maps/{_mapId}/documents";
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Everybody_on_the_map_follows_a_file_from_upload_to_ready()
    {
        await using var victor = await HubClient.ConnectAsync(_factory.HubOf("victor"));
        await victor.JoinAsync(_mapId);
        using var bob = _factory.ClientOf("bob");

        var added = await AddAsync(bob, "notes.md", "# Notes\n\nWarm food.");
        (added.Title, added.Status, added.HasText).ShouldBe(("notes.md", DocumentStatus.Processing, false));
        (await victor.NextAsync<DocumentStatusResponse>()).ShouldBe(
            new DocumentStatusResponse(_mapId, added.Id, DocumentStatus.Processing, null));
        (await victor.NextAsync<DocumentStatusResponse>()).Status.ShouldBe(DocumentStatus.Ready);
        (await victor.NextAsync<ChatMessageResponse>()).DocumentId.ShouldBe(added.Id);

        using var reader = _factory.ClientOf("victor");
        var list = await GetAsync<DocumentListResponse>(reader, _documents);
        (list.IsAvailable, list.MaxFileMegabytes, list.MaxDocuments, list.MaxPages).ShouldBe((true, 1, 20, 300));
        list.Documents.ShouldHaveSingleItem().HasText.ShouldBeTrue();
        var text = await GetAsync<DocumentTextResponse>(reader, $"{_documents}/{added.Id}/text");
        text.Passages.ShouldBe([new DocumentPassage("p1", "# Notes\n\nWarm food.", null, "Notes")]);

        using var deleted = await bob.DeleteAsync($"{_documents}/{added.Id}", Cancel);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await victor.NextAsync<DocumentStatusResponse>()).Status.ShouldBeNull();
        (await StatusAsync(reader, HttpMethod.Get, $"{_documents}/{added.Id}/text")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task File_is_always_a_download()
    {
        using var alice = _factory.ClientOf("alice");
        var added = await AddAsync(alice, "page.md", "<script>alert(1)</script>");

        using var response = await alice.GetAsync($"{_documents}/{added.Id}/file", Cancel);

        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileName.ShouldBe("page.md");
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/octet-stream");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        (await response.Content.ReadAsStringAsync(Cancel)).ShouldBe("<script>alert(1)</script>");
    }

    [Fact]
    public async Task Role_decides_what_somebody_can_do()
    {
        var id = _factory.Documents.AddReady(TestTokens.TenantId, _mapId, "Survey", "Text").Id;
        (string User, string Tenant, HttpStatusCode Change, HttpStatusCode Read)[] people =
        [
            ("victor", TestTokens.TenantId, HttpStatusCode.Forbidden, HttpStatusCode.OK),
            ("stranger", TestTokens.TenantId, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
        ];
        foreach (var (user, tenant, change, read) in people)
        {
            using var client = _factory.ClientOf(user, tenant);
            (await StatusAsync(client, HttpMethod.Post, $"{_documents}?fileName=a.md", "Text")).ShouldBe(change);
            (await StatusAsync(client, HttpMethod.Post, $"{_documents}/{id}/read-again")).ShouldBe(change);
            (await StatusAsync(client, HttpMethod.Post, $"{_documents}/{id}/draft")).ShouldBe(change);
            (await StatusAsync(client, HttpMethod.Delete, $"{_documents}/{id}")).ShouldBe(change);
            using var link = await client.PostAsJsonAsync(
                $"{_documents}/links", new { url = "https://example.com" }, Cancel);
            link.StatusCode.ShouldBe(change);
            (await StatusAsync(client, HttpMethod.Get, _documents)).ShouldBe(read);
            (await StatusAsync(client, HttpMethod.Get, $"{_documents}/{id}/text")).ShouldBe(read);
        }

        using var nobody = _factory.ClientOf(null);
        (await StatusAsync(nobody, HttpMethod.Get, _documents)).ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusAsync(nobody, HttpMethod.Post, $"{_documents}?fileName=a.md", "Text"))
            .ShouldBe(HttpStatusCode.Unauthorized);
        _model.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task File_that_cannot_be_used_is_refused_with_a_reason()
    {
        using var alice = _factory.ClientOf("alice");

        using var large = await alice.PostAsync(
            $"{_documents}?fileName=a.md", new StringContent(new string('x', (1024 * 1024) + 1)), Cancel);
        large.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await large.Content.ReadAsStringAsync(Cancel)).ShouldContain("at most 1 MB");

        using var program = await alice.PostAsync(
            $"{_documents}?fileName=a.pdf", new ByteArrayContent([0x4D, 0x5A, 0, 1]), Cancel);
        (await program.Content.ReadAsStringAsync(Cancel)).ShouldContain("not supported");
    }

    [Fact]
    public async Task Draft_is_made_by_the_Facilitator()
    {
        _model.Script("facilitator", Text("The survey is about food."));
        var id = _factory.Documents.AddReady(TestTokens.TenantId, _mapId, "Survey", "Text").Id;
        await using var victor = await HubClient.ConnectAsync(_factory.HubOf("victor"));
        await victor.JoinAsync(_mapId);
        using var bob = _factory.ClientOf("bob");

        (await StatusAsync(bob, HttpMethod.Post, $"{_documents}/{id}/draft")).ShouldBe(HttpStatusCode.Accepted);

        object next = await victor.NextAsync();
        while (next is ChatMessageDeltaResponse)
        {
            next = await victor.NextAsync();
        }

        next.ShouldBeOfType<ChatMessageResponse>().Author.Id.ShouldBe("facilitator");
    }

    [Fact]
    public async Task Adding_documents_has_its_own_rate_limit()
    {
        await using var limited = new ApiFactory().With("RateLimits:DocumentsPerMinute", "2");
        var mapId = limited.AddMap(members: ("alice", MapRole.Owner));
        using var alice = limited.ClientOf("alice");
        var documents = $"/api/maps/{mapId}/documents";

        (await StatusAsync(alice, HttpMethod.Post, $"{documents}?fileName=a.md", "A")).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(alice, HttpMethod.Post, $"{documents}?fileName=b.md", "B")).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(alice, HttpMethod.Post, $"{documents}?fileName=c.md", "C"))
            .ShouldBe(HttpStatusCode.TooManyRequests);
        (await StatusAsync(alice, HttpMethod.Get, documents)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task List_says_when_documents_are_not_set_up()
    {
        _factory.Documents.IsAvailable = false;
        using var alice = _factory.ClientOf("alice");

        var list = await GetAsync<DocumentListResponse>(alice, _documents);
        (list.IsAvailable, list.IsInternetAvailable).ShouldBe((false, true), "the internet needs only a model");
        (await StatusAsync(alice, HttpMethod.Post, $"{_documents}?fileName=a.md", "A")).ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task<DocumentResponse> AddAsync(HttpClient client, string name, string content)
    {
        using var response = await client.PostAsync(
            $"{_documents}?fileName={Uri.EscapeDataString(name)}", new ByteArrayContent(Encoding.UTF8.GetBytes(content)), Cancel);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<DocumentResponse>(Json, Cancel)).ShouldNotBeNull();
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<T>(path, Json, Cancel))!;

    private static async Task<HttpStatusCode> StatusAsync(
        HttpClient client, HttpMethod method, string path, string? content = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = content is null ? null : new StringContent(content);
        using var response = await client.SendAsync(request, Cancel);
        return response.StatusCode;
    }
}
