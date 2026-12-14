using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Documents;
using MindMapTogether.Infrastructure.Reading;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>Reading links, with a website on this computer, and the protection of our own network.</summary>
public sealed class LinkReaderTests : IAsyncLifetime
{
    private readonly WebApplication _site;
    private int _visits;
    private string _address = "";

    public LinkReaderTests()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _site = builder.Build();
        _site.Use((context, next) =>
        {
            Interlocked.Increment(ref _visits);
            return next(context);
        });
        _site.MapGet("/page", (HttpContext context) =>
        {
            context.Response.Headers.SetCookie = "session=1";
            return Results.Content("<p>Hello</p>", "text/html; charset=utf-8");
        });
        _site.MapGet("/headers", (HttpContext context) => string.Join('\n', context.Request.Headers.Keys));
        _site.MapGet("/to-page", () => Results.Redirect("/page"));
        _site.MapGet("/to-inside", () => Results.Redirect("http://inside.test/secret"));
        _site.MapGet("/to-file", (HttpContext context) =>
        {
            context.Response.StatusCode = 302;
            context.Response.Headers.Location = "file:///etc/passwd";
        });
        _site.MapGet("/loop", () => Results.Redirect("/loop"));
        _site.MapGet("/private", () => Results.StatusCode(403));
        _site.MapGet("/large", () => new string('x', (1024 * 1024) + 1));
        _site.MapGet("/bomb", async (HttpContext context) =>
        {
            context.Response.Headers.ContentEncoding = "gzip";
            await using var gzip = new GZipStream(context.Response.Body, CompressionLevel.Optimal);
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 50; i++)
            {
                await gzip.WriteAsync(zeros);
            }
        });
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _site.StartAsync(Cancel);
        _address = _site.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
    }

    public ValueTask DisposeAsync() => _site.DisposeAsync();

    [Fact]
    public async Task Page_is_read_also_after_a_redirect()
    {
        using var reader = ReaderForThisSite();

        foreach (var path in new[] { "/page", "/to-page" })
        {
            var content = await reader.ReadAsync(new Uri(_address + path), Cancel);
            Encoding.UTF8.GetString(content.Content).ShouldBe("<p>Hello</p>");
            content.ContentType.ShouldBe("text/html; charset=utf-8");
        }
    }

    [Fact]
    public async Task Nothing_about_us_or_an_earlier_visit_is_sent()
    {
        using var reader = ReaderForThisSite();
        await reader.ReadAsync(new Uri(_address + "/page"), Cancel);

        var headers = Encoding.UTF8.GetString((await reader.ReadAsync(new Uri(_address + "/headers"), Cancel)).Content)
            .Split('\n');

        headers.Except(["traceparent"]).ShouldBe(
            ["Accept", "Host", "User-Agent", "Accept-Encoding", "Accept-Language"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("/to-inside", "Only public websites")]
    [InlineData("/to-file", "Only public websites")]
    [InlineData("/loop", "too many times")]
    [InlineData("/private", "sign-in")]
    [InlineData("/missing", "does not exist")]
    [InlineData("/large", "too large")]
    [InlineData("/bomb", "too large")]
    public async Task Problem_is_explained(string path, string explanation)
    {
        using var reader = ReaderForThisSite();

        (await ProblemAsync(reader, _address + path)).ShouldContain(explanation);
    }

    [Theory]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://localhost")]
    [InlineData("http://[::1]")]
    [InlineData("http://[::ffff:127.0.0.1]")]
    [InlineData("http://2130706433")]
    [InlineData("http://0x7f.1")]
    [InlineData("http://169.254.169.254/metadata/instance")]
    [InlineData("http://168.63.129.16")]
    [InlineData("https://example.com:8443")]
    public async Task Address_inside_is_refused(string url)
    {
        using var reader = new LinkReader(Options.Create(new DocumentOptions()));

        (await ProblemAsync(reader, url)).ShouldContain("Only public websites");
    }

    [Fact]
    public async Task Website_with_the_real_rules_is_never_visited_on_this_computer()
    {
        using var reader = new LinkReader(Options.Create(new DocumentOptions()));

        (await ProblemAsync(reader, _address + "/page")).ShouldContain("Only public websites");

        _visits.ShouldBe(0);
    }

    [Fact]
    public async Task Name_is_refused_when_one_of_its_addresses_is_inside()
    {
        using var reader = new LinkReader(Options.Create(new DocumentOptions()), LinkRules.Default with
        {
            ResolveAsync = (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse("93.184.215.14"), IPAddress.Loopback]),
        });

        (await ProblemAsync(reader, "http://rebind.test")).ShouldContain("Only public websites");
    }

    [Theory]
    [InlineData("93.184.215.14", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("2606:4700::6810:84e5", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("127.8.8.8", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("168.63.129.16", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("2002:a00:1::", false)]
    [InlineData("fc00::1", false)]
    [InlineData("fd12:3456::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("2001:db8::1", false)]
    public void Only_addresses_on_the_internet_are_public(string address, bool expected) =>
        PublicAddresses.Contains(IPAddress.Parse(address)).ShouldBe(expected);

    /// <summary>Allows the website of this test, and nothing else: "inside.test" is an address inside.</summary>
    private static LinkReader ReaderForThisSite() => new(
        Options.Create(new DocumentOptions { MaxFileMegabytes = 1 }),
        new LinkRules(
            (host, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse(host == "inside.test" ? "10.0.0.1" : host)]),
            IPAddress.IsLoopback, _ => true));

    private static async Task<string> ProblemAsync(LinkReader reader, string url) =>
        (await Should.ThrowAsync<DocumentProblemException>(() => reader.ReadAsync(new Uri(url), Cancel))).Message;
}
