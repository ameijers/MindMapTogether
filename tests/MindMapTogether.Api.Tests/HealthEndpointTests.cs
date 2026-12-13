using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace MindMapTogether.Api.Tests;

public sealed class HealthEndpointTests
{
    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.Unauthorized)]
    public async Task Liveness_is_only_open_in_development(
        string environment, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory();
        await using var app = factory.WithWebHostBuilder(host => host.UseEnvironment(environment));
        using var client = app.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/alive", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(expected);
    }
}
