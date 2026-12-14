using System.Net.Http.Headers;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Application;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Tests;

/// <summary>
/// The real API with its real sign-in. The data is in memory, unless <see cref="UsesDatabase"/> is set.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<MapHub>
{
    private readonly Dictionary<string, string> _settings = new()
    {
        ["AzureAd:TenantId"] = TestTokens.TenantId,
        ["AzureAd:ClientId"] = TestTokens.ClientId,
        ["AzureAd:WebClientId"] = TestTokens.WebClientId,

        // Nothing listens here. The dummy key matters: without one, the client would sign in to
        // Azure with the account of whoever runs the tests.
        ["ConnectionStrings:cosmos"] = "AccountEndpoint=https://localhost:1/;AccountKey=AAAA",

        // Tests never call real models, also when the user secrets of a developer have an endpoint.
        ["Foundry:Endpoint"] = "",
        ["Search:Endpoint"] = "",
        ["ConnectionStrings:blobs"] = "",

        // The same for telemetry and SignalR: what tests do stays on this computer.
        ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = "",
        ["Azure:SignalR:Endpoint"] = "",
    };

    public bool UsesDatabase { get; init; }

    /// <summary>Without one, the API runs without agents.</summary>
    internal IChatModelFactory? Models { get; init; }

    internal InMemoryMapStore Store { get; } = new();

    internal InMemoryDocuments Documents { get; } = new();

    public ApiFactory With(string setting, string value)
    {
        _settings[setting] = value;
        return this;
    }

    public HttpClient ClientOf(string? userId, string tenantId = TestTokens.TenantId) =>
        ClientWithToken(userId is null ? null : TestTokens.For(userId, tenantId));

    public HttpClient ClientWithToken(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    public HubConnection HubOf(string userId, string tenantId = TestTokens.TenantId) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(Server.BaseAddress, MapHub.Path), HttpTransportType.LongPolling, options =>
            {
                options.HttpMessageHandlerFactory = _ => Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(TestTokens.For(userId, tenantId));
            })
            .AddJsonProtocol(options => MapJson.Configure(options.PayloadSerializerOptions))
            .Build();

    /// <summary>A map with these people on it. There is no way to add members through the API yet.</summary>
    internal string AddMap(string tenantId = TestTokens.TenantId, params (string UserId, MapRole Role)[] members)
    {
        var mapId = Guid.CreateVersion7().ToString();
        var owner = new Actor(ActorKind.Human, members[0].UserId, members[0].UserId);
        var now = DateTimeOffset.UtcNow;
        Store.Add(
            new Map(
                mapId, tenantId, "Shared map", "Goal", OutcomeType.Plan, Phase.Seed, owner.Id,
                [.. members.Select(member => new MapMember(member.UserId, member.UserId, member.Role))],
                MapService.DefaultSettings, 0, now, now),
            MapState.Create(tenantId, mapId, "root", "Shared map", owner, now));
        return mapId;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        foreach (var (setting, value) in _settings)
        {
            builder.UseSetting(setting, value);
        }

        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<AzureMonitorOptions>(options => options.Credential = null);
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.TrustTestKey);
            if (Models is not null)
            {
                services.AddSingleton(Models);
            }

            if (UsesDatabase)
            {
                return;
            }

            services.AddSingleton<IMapRepository>(Store);
            services.AddSingleton<IOperationRepository>(Store);
            services.AddSingleton<IChatRepository>(Store);
            services.AddSingleton<IRunRepository>(Store);
            services.AddSingleton<IUsageRepository>(Store);
            services.AddSingleton<IDocumentRepository>(Documents);
            services.AddSingleton<IDocumentStore>(Documents);
            services.AddSingleton<IDocumentReader>(Documents);
            services.AddSingleton<ILinkReader>(Documents);
            services.AddSingleton<IKnowledgeService>(Documents);
        });
    }
}
