using MindMapTogether.Api.Contracts;

namespace MindMapTogether.Api.Security;

internal static class ConfigEndpoint
{
    /// <summary>
    /// Tells the web app where to sign in, so that one build works in every environment. These values
    /// are in the address bar of everybody who signs in, so there is nothing secret about them.
    /// </summary>
    public static void MapConfigEndpoint(this WebApplication app)
    {
        var section = app.Configuration.GetSection(AuthenticationSetup.Section);
        var instance = section["Instance"] ?? throw new InvalidOperationException("AzureAd:Instance is required.");
        var config = new ConfigResponse(
            $"{instance.TrimEnd('/')}/{section["TenantId"]}",
            section["WebClientId"]!,
            $"api://{section["ClientId"]}/{AuthenticationSetup.Scope}");

        app.MapGet("/api/config", () => config).AllowAnonymous();
    }
}
