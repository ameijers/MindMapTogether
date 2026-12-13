using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Connections;

namespace MindMapTogether.Api.Tests;

/// <summary>Which tokens get in. Everything here goes through the real token validation.</summary>
public sealed class SignInTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Maps = "/api/maps";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Valid_token_gets_in() =>
        (await StatusAsync(Maps, TestTokens.For("alice"))).ShouldBe(HttpStatusCode.OK);

    [Theory]
    [InlineData("GET", "/api/maps")]
    [InlineData("POST", "/api/maps")]
    [InlineData("GET", "/api/maps/x")]
    [InlineData("PATCH", "/api/maps/x")]
    [InlineData("DELETE", "/api/maps/x")]
    [InlineData("GET", "/api/maps/x/snapshot")]
    [InlineData("GET", "/api/maps/x/operations?since=0")]
    [InlineData("GET", "/api/maps/x/messages")]
    [InlineData("POST", "/hubs/map/negotiate?negotiateVersion=1")]
    public async Task Nothing_works_without_a_token(string method, string path)
    {
        using var client = factory.ClientOf(null);
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        using var response = await client.SendAsync(request, Cancel);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Invalid_tokens_are_refused()
    {
        var tokens = new Dictionary<string, string>
        {
            ["another tenant"] = TestTokens.For("alice", tenantId: TestTokens.OtherTenantId),
            ["another audience"] = TestTokens.For("alice", audience: Guid.NewGuid().ToString()),
            ["another signature"] = TestTokens.For("alice", isForged: true),
            ["expired"] = TestTokens.For("alice", isExpired: true),
            ["not a token"] = "nonsense",
        };

        foreach (var (reason, token) in tokens)
        {
            (await StatusAsync(Maps, token)).ShouldBe(HttpStatusCode.Unauthorized, reason);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other_scope")]
    public async Task Token_without_our_scope_is_refused(string? scope) =>
        (await StatusAsync(Maps, TestTokens.For("alice", scope: scope)))
            .ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);

    [Theory]
    [InlineData("tid")]
    [InlineData("oid")]
    public async Task Token_without_tenant_or_user_is_refused(string claim) =>
        (await StatusAsync(Maps, TestTokens.For("alice", omit: claim)))
            .ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);

    [Fact]
    public async Task Token_in_the_url_only_works_for_the_hub()
    {
        var token = TestTokens.For("alice");

        (await StatusAsync($"{Maps}?access_token={token}", null)).ShouldBe(HttpStatusCode.Unauthorized);

        using var client = factory.ClientOf(null);
        using var response = await client.PostAsync(
            new Uri($"/hubs/map/negotiate?negotiateVersion=1&access_token={token}", UriKind.Relative), null, Cancel);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Cancel)).ShouldContain(nameof(HttpTransportType.WebSockets));
    }

    [Fact]
    public async Task Token_in_the_url_does_not_end_up_in_traces()
    {
        // The trace of a request ends just after its response, so we have to wait for it.
        var finished = new TaskCompletionSource();
        var values = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (values)
                {
                    values.AddRange(activity.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
                    if (activity.Kind == ActivityKind.Server
                        && values.Exists(value => value.Contains("/hubs/map", StringComparison.Ordinal)))
                    {
                        finished.TrySetResult();
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var token = TestTokens.For("alice");

        using var client = factory.ClientOf(null);
        using var response = await client.PostAsync(
            new Uri($"/hubs/map/negotiate?negotiateVersion=1&access_token={token}", UriKind.Relative), null, Cancel);

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancel);
        lock (values)
        {
            values.ShouldNotContain(value => value.Contains(token, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("AzureAd:TenantId", "", "docs/setup-entra.md")]
    [InlineData("AzureAd:ClientId", "", "docs/setup-entra.md")]
    [InlineData("AzureAd:WebClientId", "", "docs/setup-entra.md")]
    [InlineData("AzureAd:TenantId", "common", "one tenant")]
    [InlineData("AzureAd:TenantId", "organizations", "one tenant")]
    public async Task Api_does_not_start_with_incomplete_sign_in_settings(
        string setting, string value, string expectedMessage)
    {
        await using var broken = new ApiFactory().With(setting, value);

        Should.Throw<InvalidOperationException>(() => broken.CreateClient())
            .Message.ShouldContain(expectedMessage);
    }

    [Fact]
    public async Task Web_app_can_read_where_to_sign_in_without_a_token()
    {
        using var client = factory.ClientOf(null);

        var config = await client.GetStringAsync(new Uri("/api/config", UriKind.Relative), Cancel);

        // The complete answer: nothing else of the settings may ever leak through this endpoint.
        JsonNode.DeepEquals(JsonNode.Parse(config), new JsonObject
        {
            ["authority"] = $"https://login.microsoftonline.com/{TestTokens.TenantId}",
            ["clientId"] = TestTokens.WebClientId,
            ["scope"] = $"api://{TestTokens.ClientId}/access_as_user",
        }).ShouldBeTrue(config);
    }

    private async Task<HttpStatusCode> StatusAsync(string path, string? token)
    {
        using var client = factory.ClientWithToken(token);
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancel);
        return response.StatusCode;
    }
}
