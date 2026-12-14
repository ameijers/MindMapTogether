using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace MindMapTogether.Api.Tests;

public sealed class HealthEndpointTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Liveness_is_open_and_says_only_one_word(string environment)
    {
        using var response = await GetAsync("/alive", environment);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe("Healthy");
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public async Task All_checks_together_are_only_open_in_development(string environment, bool isOpen)
    {
        using var response = await GetAsync("/health", environment);

        (response.StatusCode != HttpStatusCode.Unauthorized).ShouldBe(isOpen);
    }

    private static async Task<HttpResponseMessage> GetAsync(string path, string environment)
    {
        await using var factory = new ApiFactory();
        await using var app = factory.WithWebHostBuilder(host => host.UseEnvironment(environment));
        using var client = app.CreateClient();
        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }
}
