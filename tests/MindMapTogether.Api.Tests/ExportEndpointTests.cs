using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Tests;

public sealed class ExportEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>A real PNG of 1 by 1 pixel.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("markdown", "text/markdown")]
    [InlineData("json", "application/json")]
    [InlineData("opml", "text/x-opml")]
    [InlineData("word", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task A_Viewer_can_download_every_format(string format, string contentType)
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: [("owner", MapRole.Owner), (user, MapRole.Viewer)]);
        using var viewer = factory.ClientOf(user);

        using var response = await viewer.GetAsync($"/api/maps/{mapId}/export/{format}", Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(contentType);
        response.Content.Headers.ContentDisposition!.FileName!.ShouldStartWith("Shared map ");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        (await response.Content.ReadAsByteArrayAsync(Cancel)).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Word_report_can_get_the_image_of_the_map()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        using var owner = factory.ClientOf(user);

        using var image = new ByteArrayContent(Png);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var response = await owner.PostAsync($"/api/maps/{mapId}/export/word", image, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.FileName!.ShouldEndWith(".docx");
    }

    [Fact]
    public async Task Word_report_refuses_an_image_that_is_not_a_PNG()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        using var owner = factory.ClientOf(user);

        using var image = new ByteArrayContent(Encoding.UTF8.GetBytes("<svg/>"));
        using var response = await owner.PostAsync($"/api/maps/{mapId}/export/word", image, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Somebody_outside_the_map_or_the_tenant_gets_nothing()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        var foreignMapId = factory.AddMap(TestTokens.OtherTenantId, (user, MapRole.Owner));
        using var stranger = factory.ClientOf(NewUser());
        using var member = factory.ClientOf(user);

        (await StatusAsync(stranger, $"/api/maps/{mapId}/export/json")).ShouldBe(HttpStatusCode.NotFound);

        // The same user id, but the map is in another tenant.
        (await StatusAsync(member, $"/api/maps/{foreignMapId}/export/json")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_format_does_not_exist()
    {
        var user = NewUser();
        var mapId = factory.AddMap(members: (user, MapRole.Owner));
        using var owner = factory.ClientOf(user);

        (await StatusAsync(owner, $"/api/maps/{mapId}/export/pdf")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Exported_JSON_becomes_a_new_map_of_whoever_imports_it()
    {
        var alice = NewUser();
        var mapId = factory.AddMap(members: (alice, MapRole.Owner));
        using var owner = factory.ClientOf(alice);
        var file = await owner.GetByteArrayAsync($"/api/maps/{mapId}/export/json", Cancel);

        var bob = NewUser();
        using var importer = factory.ClientOf(bob);
        using var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await importer.PostAsync("/api/maps/import", content, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var map = (await response.Content.ReadFromJsonAsync<MapResponse>(MapJson.CreateOptions(), Cancel)).ShouldNotBeNull();
        map.Id.ShouldNotBe(mapId);
        map.Title.ShouldBe("Shared map");
        map.MyRole.ShouldBe(MapRole.Owner);
        response.Headers.Location!.ToString().ShouldBe($"/api/maps/{map.Id}");

        var snapshot = await importer.GetFromJsonAsync<SnapshotResponse>(
            $"/api/maps/{map.Id}/snapshot", MapJson.CreateOptions(), Cancel);
        snapshot.ShouldNotBeNull().Nodes.ShouldHaveSingleItem().Label.ShouldBe("Shared map");

        // The original map stays out of reach.
        (await StatusAsync(importer, $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Import_refuses_a_file_that_is_not_an_exported_map()
    {
        using var client = factory.ClientOf(NewUser());
        using var content = new StringContent("{\"hello\":\"world\"}", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/maps/import", content, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static string NewUser() => Guid.NewGuid().ToString();

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Cancel);
        return response.StatusCode;
    }
}
