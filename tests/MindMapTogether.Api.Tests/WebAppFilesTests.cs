using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace MindMapTogether.Api.Tests;

/// <summary>The API with a small web app next to it, as after `dotnet publish`.</summary>
public sealed class WebAppFilesTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("mindmap-web-");

    public WebAppFilesTests()
    {
        File.WriteAllText(Path.Combine(_root.FullName, "index.html"), "<title>Start page</title>");
        File.WriteAllText(Path.Combine(_root.FullName, "redirect.html"), "<title>Redirect page</title>");
        _root.CreateSubdirectory("assets");
        File.WriteAllText(Path.Combine(_root.FullName, "assets", "index-abc123.js"), "start();");
    }

    public void Dispose() => _root.Delete(recursive: true);

    [Theory]
    [InlineData("/", "Start page")]
    [InlineData("/maps/0199d4c1-aaaa-7000-8000-000000000001", "Start page")]
    [InlineData("/apiary", "Start page")]
    [InlineData("/redirect.html", "Redirect page")]
    [InlineData("/assets/index-abc123.js", "start();")]
    public async Task Pages_and_files_open_without_signing_in(string path, string expected)
    {
        using var response = await GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain(expected);
        response.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem().ShouldContain("frame-ancestors 'self'");
    }

    [Theory]
    [InlineData("/", "no-cache")]
    [InlineData("/maps/1", "no-cache")]
    [InlineData("/assets/index-abc123.js", "public, max-age=31536000, immutable")]
    public async Task Only_files_with_a_hash_in_their_name_are_kept_by_the_browser(string path, string expected)
    {
        using var response = await GetAsync(path);

        response.Headers.CacheControl!.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/unknown")]
    [InlineData("/hubs/unknown")]
    [InlineData("/assets/unknown.js")]
    public async Task An_unknown_address_is_not_the_start_page(string path)
    {
        using var anonymous = await GetAsync(path);
        using var signedIn = await GetAsync(path, "anna");

        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_data_still_needs_signing_in()
    {
        using var response = await GetAsync("/api/maps");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? userId = null)
    {
        await using var factory = new ApiFactory();
        await using var app = factory.WithWebHostBuilder(host => host.UseWebRoot(_root.FullName));
        using var client = app.CreateClient();
        if (userId is not null)
        {
            client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.For(userId));
        }

        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }
}
