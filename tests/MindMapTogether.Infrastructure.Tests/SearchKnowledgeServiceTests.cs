using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Core.Pipeline;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Infrastructure.Knowledge;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>What we ask of the search service. There is no emulator, so these look at the requests.</summary>
public sealed class SearchKnowledgeServiceTests : IDisposable
{
    private const string Filter = "tenantId eq 'tenant-1' and mapId eq 'map-1'";

    private readonly FakeSearch _search = new();
    private readonly HttpClientTransport _transport;
    private readonly SearchKnowledgeService _service;

    public SearchKnowledgeServiceTests()
    {
        _transport = new HttpClientTransport(_search);
        _service = new SearchKnowledgeService(
            "https://search.test", new FakeEmbedder(), new FakeCredential(), _transport);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static DocumentInfo Document { get; } = new(
        "doc-1", "tenant-1", "map-1", DocumentKind.Link, DocumentFormat.WebPage, "Guide", "https://example.com", 10,
        DocumentStatus.Processing, null, null, false, 1, new Actor(ActorKind.Human, "alice", "Alice"),
        DateTimeOffset.UnixEpoch, null);

    public void Dispose()
    {
        _service.Dispose();
        _transport.Dispose();
        _search.Dispose();
    }

    [Fact]
    public async Task Search_is_on_words_and_meaning_within_one_map()
    {
        _search.Found.Add(Entry("tenant-1", "map-1", "doc-1", new string('x', 600)));

        var found = (await _service.SearchAsync("tenant-1", "map-1", "warm food?", 5, Cancel)).ShouldHaveSingleItem();

        var query = _search.Queries.ShouldHaveSingleItem();
        query.GetProperty("filter").GetString().ShouldBe(Filter);
        query.GetProperty("search").GetString().ShouldBe("warm food?");
        query.GetProperty("top").GetInt32().ShouldBe(5);
        query.GetProperty("vectorFilterMode").GetString().ShouldBe("preFilter");
        query.GetProperty("vectorQueries")[0].GetProperty("fields").GetString().ShouldBe("vector");
        found.Text.Length.ShouldBe(600);
        found.Source.Snippet.ShouldNotBeNull().Length.ShouldBe(500);
        (found.Source with { Snippet = null }).ShouldBe(
            new SourceRef(SourceKind.Web, "doc-1", "Guide", "Costs", null, "https://example.com", "p1"));
    }

    [Fact]
    public async Task Answer_about_another_map_is_never_passed_on()
    {
        _search.Found.Add(Entry("tenant-2", "map-1", "doc-9", "Secret"));
        _search.Found.Add(Entry("tenant-1", "map-2", "doc-8", "Secret"));

        (await _service.SearchAsync("tenant-1", "map-1", "secret", 5, Cancel)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("x' or tenantId ne '", "tenantId eq 'x'' or tenantId ne ''' and mapId eq 'm'")]
    [InlineData("ten\"ant", "tenantId eq 'ten\"ant' and mapId eq 'm'")]
    public void Odd_characters_cannot_change_the_filter(string tenantId, string expected) =>
        SearchKnowledgeService.FilterOf(tenantId, "m").ShouldBe(expected);

    [Theory]
    [InlineData("", "map")]
    [InlineData("tenant", " ")]
    public void Filter_cannot_be_made_without_tenant_and_map(string tenantId, string mapId) =>
        Should.Throw<ArgumentException>(() => SearchKnowledgeService.FilterOf(tenantId, mapId));

    [Fact]
    public async Task Passages_are_added_and_those_of_an_earlier_version_removed()
    {
        _search.Found.Add(Entry("tenant-1", "map-1", "doc-1", "Old", number: 3));

        var tokens = await _service.IndexAsync(
            "tenant-1", Document, [new("p1", "Soup", null, "Costs"), new("p2", "Bread", null, null)], Cancel);

        tokens.ShouldBe(20);
        var added = _search.Actions[0];
        added.Select(action => action.GetProperty("id").GetString()).ShouldBe(["doc-1-1", "doc-1-2"]);
        foreach (var action in added)
        {
            action.GetProperty("tenantId").GetString().ShouldBe("tenant-1");
            action.GetProperty("mapId").GetString().ShouldBe("map-1");
            action.GetProperty("vector").GetArrayLength().ShouldBe(3);
        }

        _search.Queries.ShouldHaveSingleItem().GetProperty("filter").GetString().ShouldBe(
            $"{Filter} and documentId eq 'doc-1' and number gt 2");
        var removed = _search.Actions[1].ShouldHaveSingleItem();
        removed.GetProperty("@search.action").GetString().ShouldBe("delete");
        removed.GetProperty("id").GetString().ShouldBe("doc-1-3");

        await Should.ThrowAsync<ArgumentException>(() => _service.IndexAsync("tenant-2", Document, [], Cancel));
    }

    [Fact]
    public async Task Removing_stays_within_the_map()
    {
        await _service.RemoveDocumentAsync("tenant-1", "map-1", "doc-1", Cancel);
        await _service.RemoveMapAsync("tenant-1", "map-1", Cancel);

        _search.Queries.Select(query => query.GetProperty("filter").GetString())
            .ShouldBe([$"{Filter} and documentId eq 'doc-1'", Filter]);
        _search.Actions.ShouldBeEmpty("nothing was found");
    }

    [Fact]
    public async Task Index_is_made_once_and_is_small()
    {
        await _service.SearchAsync("tenant-1", "map-1", "one", 5, Cancel);
        await _service.SearchAsync("tenant-1", "map-1", "two", 5, Cancel);

        var index = _search.Indexes.ShouldHaveSingleItem();
        var fields = index.GetProperty("fields").EnumerateArray()
            .ToDictionary(field => field.GetProperty("name").GetString()!, field => field);
        fields["tenantId"].GetProperty("filterable").GetBoolean().ShouldBeTrue();
        fields["mapId"].GetProperty("filterable").GetBoolean().ShouldBeTrue();
        fields["vector"].GetProperty("stored").GetBoolean().ShouldBeFalse();
        fields["vector"].GetProperty("dimensions").GetInt32().ShouldBe(3);
    }

    private static Dictionary<string, object?> Entry(
        string tenantId, string mapId, string documentId, string text, int number = 1) => new()
        {
            ["@search.score"] = 1.0,
            ["id"] = $"{documentId}-{number}",
            ["tenantId"] = tenantId,
            ["mapId"] = mapId,
            ["documentId"] = documentId,
            ["passageId"] = $"p{number}",
            ["number"] = number,
            ["kind"] = "Web",
            ["title"] = "Guide",
            ["url"] = "https://example.com",
            ["location"] = "Costs",
            ["section"] = "Costs",
            ["text"] = text,
        };

    private sealed class FakeEmbedder : IEmbedder
    {
        public int Dimensions => 3;

        public Task<Embeddings> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
            Task.FromResult(new Embeddings(
                [.. texts.Select(_ => new ReadOnlyMemory<float>([0.1f, 0.2f, 0.3f]))], texts.Count * 10));
    }

    private sealed class FakeCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("token", DateTimeOffset.MaxValue);

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }

    private sealed class FakeSearch : HttpMessageHandler
    {
        public List<Dictionary<string, object?>> Found { get; } = [];

        public List<JsonElement> Queries { get; } = [];

        public List<List<JsonElement>> Actions { get; } = [];

        public List<JsonElement> Indexes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var json = JsonDocument.Parse(body).RootElement;
            if (request.Method == HttpMethod.Put)
            {
                Indexes.Add(json);
                return Answer(HttpStatusCode.Created, body);
            }

            if (path.EndsWith("search.index", StringComparison.Ordinal))
            {
                var actions = json.GetProperty("value").EnumerateArray().ToList();
                Actions.Add(actions);
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(new
                {
                    value = actions.Select(action => new
                    {
                        key = action.GetProperty("id").GetString(),
                        status = true,
                        statusCode = 200,
                    }),
                }));
            }

            Queries.Add(json);
            return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(new { value = Found }));
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
