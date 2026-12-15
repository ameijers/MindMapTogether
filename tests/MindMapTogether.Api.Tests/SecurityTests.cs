using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MindMapTogether.Api.Security;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Tests;

public sealed class SecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Owner = "security-owner";

    /// <summary>Values for the parts of an address that are not the map, and for the questions after it.</summary>
    private const string Query = "?since=0&rounds=1&count=5&fileName=a.txt";

    private const string Body = """{"fromId":"a","toId":"b","url":"https://example.com/","goal":"x","text":"x"}""";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static TheoryData<string, string?> Answers => new()
    {
        { "/api/config", null },
        { "/api/maps", null },
        { "/api/maps", Owner },
        { "/api/maps/unknown", Owner },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task Every_answer_tells_the_browser_what_the_app_may_do(string path, string? userId)
    {
        using var client = factory.ClientOf(userId);

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancel);

        var policy = response.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem();
        policy.ShouldContain("frame-ancestors 'self'");
        policy.ShouldContain("script-src 'self';");
        policy.ShouldContain("object-src 'none'");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("Referrer-Policy").ShouldBe(["no-referrer"]);
    }

    [Fact]
    public void The_browser_talks_only_to_us_the_sign_in_service_and_SignalR()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AzureAd:Instance"] = "https://login.microsoftonline.com/",
            ["Azure:SignalR:Endpoint"] = "https://signalr-test.service.signalr.net",
        }).Build();

        var policy = SecurityHeaders.ContentPolicyOf(configuration);

        policy.ShouldContain(
            "connect-src 'self' https://login.microsoftonline.com https://signalr-test.service.signalr.net "
            + "wss://signalr-test.service.signalr.net;");
        policy.ShouldContain("frame-src 'self' https://login.microsoftonline.com;");
        policy.ShouldNotContain("unsafe-eval");
        policy.ShouldNotContain("*");

        var local = SecurityHeaders.ContentPolicyOf(new ConfigurationBuilder().Build());
        local.ShouldContain("connect-src 'self';");
        local.ShouldContain("frame-src 'self';");
    }

    [Fact]
    public async Task Azure_answers_tell_the_browser_to_keep_using_HTTPS()
    {
        await using var production = factory.WithWebHostBuilder(host => host.UseEnvironment("Production"));
        using var client = production.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/config", UriKind.Relative), Cancel);

        response.Headers.GetValues("Strict-Transport-Security").ShouldBe(["max-age=31536000"]);
    }

    [Fact]
    public async Task Development_answers_leave_HTTPS_to_the_browser()
    {
        using var client = factory.ClientOf(null);

        using var response = await client.GetAsync(new Uri("/api/config", UriKind.Relative), Cancel);

        response.Headers.Contains("Strict-Transport-Security").ShouldBeFalse();
    }

    /// <summary>
    /// Every address of a map, also one added later, answers somebody who is not a member exactly as
    /// for a map that doesn't exist: nobody learns that a map exists, in this tenant or in another.
    /// </summary>
    [Fact]
    public async Task Somebody_who_is_not_a_member_cannot_tell_a_map_exists_on_any_address()
    {
        var mapId = factory.AddMap(members: (Owner, MapRole.Owner));
        using var stranger = factory.ClientOf("security-stranger");
        using var otherTenant = factory.ClientOf(Owner, TestTokens.OtherTenantId);
        var routes = MapRoutes().ToList();

        routes.Count.ShouldBeGreaterThan(20);
        var notNotFound = new List<string>();
        foreach (var (method, pattern) in routes)
        {
            var unknown = AddressOf(pattern, Guid.CreateVersion7().ToString());
            var known = AddressOf(pattern, mapId);
            var route = $"{method} {pattern}";

            var missing = await StatusAsync(stranger, method, unknown);
            (await StatusAsync(stranger, method, known)).ShouldBe(missing, route);
            if (missing != HttpStatusCode.NotFound)
            {
                notNotFound.Add($"{route}: {(int)missing}");
            }
            (await StatusAsync(otherTenant, method, known))
                .ShouldBe(await StatusAsync(otherTenant, method, unknown), route);
        }

        notNotFound.ShouldBeEmpty();
    }

    [Fact]
    public async Task Relation_suggestions_have_a_limit_of_their_own()
    {
        await using var limited = new ApiFactory().With("RateLimits:SuggestionsPerMinute", "2");
        var mapId = limited.AddMap(members: (Owner, MapRole.Owner));
        using var owner = limited.ClientOf(Owner);
        var address = $"/api/maps/{mapId}/relation-suggestion";

        for (var i = 0; i < 2; i++)
        {
            (await StatusAsync(owner, "POST", address)).ShouldNotBe(HttpStatusCode.TooManyRequests);
        }

        (await StatusAsync(owner, "POST", address)).ShouldBe(HttpStatusCode.TooManyRequests);
        (await StatusAsync(owner, "GET", $"/api/maps/{mapId}")).ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>All addresses with a map in them, read from the app itself.</summary>
    private IEnumerable<(string Method, string Pattern)> MapRoutes()
    {
        var sources = factory.Services.GetServices<EndpointDataSource>();
        foreach (var endpoint in sources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>())
        {
            var pattern = endpoint.RoutePattern.RawText ?? string.Empty;
            if (!pattern.StartsWith("/api/maps/{", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
            {
                yield return (method, pattern);
            }
        }
    }

    /// <summary>The first part after /api/maps/ is the map; any other part gets a made-up value.</summary>
    private static string AddressOf(string pattern, string mapId)
    {
        var parts = pattern.Split('/');
        parts[3] = mapId;
        for (var i = 4; i < parts.Length; i++)
        {
            parts[i] = parts[i] switch
            {
                "{format}" => "json",
                ['{', ..] => "unknown",
                var part => part,
            };
        }

        return string.Join('/', parts) + Query;
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string method, string address)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(address, UriKind.Relative));
        if (method is "POST" or "PATCH" or "PUT")
        {
            request.Content = new StringContent(Body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Cancel);
        return response.StatusCode;
    }
}
