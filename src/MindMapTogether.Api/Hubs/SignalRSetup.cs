using Azure.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Azure.SignalR;
using MindMapTogether.Api.RateLimiting;
using MindMapTogether.Application;
using MindMapTogether.Application.Live;

namespace MindMapTogether.Api.Hubs;

internal static class SignalRSetup
{
    /// <summary>The endpoint of an Azure SignalR Service; empty means that the API does it itself.</summary>
    public const string EndpointSetting = "Azure:SignalR:Endpoint";

    /// <summary>Room for an Outcome with long texts, and not much more.</summary>
    private const int MaxMessageBytes = 256 * 1024;

    public static WebApplicationBuilder AddMapHub(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<PresenceTracker>();
        builder.Services.AddSingleton<IMapActivity>(services => services.GetRequiredService<PresenceTracker>());
        builder.Services.AddSingleton<HubMapNotifier>();
        builder.Services.AddSingleton<IMapNotifier>(services => services.GetRequiredService<HubMapNotifier>());
        builder.Services.AddSingleton<IUserIdProvider, UserIdProvider>();
        builder.Services.AddSingleton<HubRateLimitFilter>();

        var signalR = builder.Services
            .AddSignalR(options =>
            {
                options.MaximumReceiveMessageSize = MaxMessageBytes;
                options.AddFilter<HubRateLimitFilter>();
            })
            .AddJsonProtocol(options => MapJson.Configure(options.PayloadSerializerOptions));

        if (builder.Configuration[EndpointSetting] is { Length: > 0 } endpoint)
        {
            signalR.AddAzureSignalR(options =>
                options.Endpoints = [new ServiceEndpoint(new Uri(endpoint), new DefaultAzureCredential())]);
        }

        return builder;
    }

    /// <summary>
    /// Calls within a connection are limited by <see cref="HubRateLimitFilter"/>. The connection
    /// itself closes when the token expires; the client then connects again with a new one.
    /// </summary>
    public static void MapMapHub(this WebApplication app) =>
        app.MapHub<MapHub>(MapHub.Path, options => options.CloseOnAuthenticationExpiration = true)
            .RequireAuthorization()
            .DisableRateLimiting();
}
