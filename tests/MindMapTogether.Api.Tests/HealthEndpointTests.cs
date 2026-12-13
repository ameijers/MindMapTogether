using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MindMapTogether.Api.Tests;

public sealed class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task Health_endpoints_return_ok_in_development(string path)
    {
        var status = await GetStatusAsync("Development", path);

        status.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task Health_endpoints_are_not_exposed_in_production(string path)
    {
        var status = await GetStatusAsync("Production", path);

        status.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<HttpStatusCode> GetStatusAsync(string environment, string path)
    {
        await using var app = factory.WithWebHostBuilder(host => host.UseEnvironment(environment));
        using var client = app.CreateClient();
        using var response = await client.GetAsync(
            new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
