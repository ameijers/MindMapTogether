using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Identity;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MindMapTogether.Infrastructure.Blobs;
using MindMapTogether.Infrastructure.Cosmos;
using MindMapTogether.Infrastructure.Tests;

[assembly: AssemblyFixture(typeof(CosmosFixture))]

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>
/// One Cosmos DB and one blob storage for all tests. Starts the emulators from the AppHost, or uses
/// the database "mindmap-tests" of the account in MINDMAP_TEST_COSMOS_ENDPOINT. Every test uses its
/// own tenants, so tests do not see each other's data.
/// </summary>
public sealed class CosmosFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

    private DistributedApplication? _app;
    private CosmosClient? _client;
    private CosmosContainers? _containers;
    private BlobDocumentStore? _blobs;
    private string _connectionString = string.Empty;
    private string _database = CosmosOptions.DefaultDatabase;
    private string? _unavailable;

    internal CosmosContainers Containers
    {
        get
        {
            Assert.SkipWhen(_unavailable is not null, _unavailable ?? string.Empty);
            return _containers!;
        }
    }

    internal string ConnectionString
    {
        get
        {
            _ = Containers;
            return _connectionString;
        }
    }

    internal string Database => _database;

    /// <summary>Only with the emulators.</summary>
    internal BlobDocumentStore Blobs
    {
        get
        {
            _ = Containers;
            Assert.SkipWhen(_blobs is null, "There is no storage emulator.");
            return _blobs!;
        }
    }

    internal CosmosDocumentRepository Documents => new(Containers);

    internal CosmosMapRepository Maps => new(Containers);

    internal CosmosOperationRepository Operations =>
        new(Containers, NullLogger<CosmosOperationRepository>.Instance);

    internal CosmosChatRepository Chat => new(Containers);

    internal CosmosRunRepository Runs => new(Containers);

    internal CosmosUsageRepository Usage => new(Containers);

    public async ValueTask InitializeAsync()
    {
        var options = new CosmosClientOptions();
        InfrastructureExtensions.ConfigureCosmosClient(options);

        if (Environment.GetEnvironmentVariable("MINDMAP_TEST_COSMOS_ENDPOINT") is { Length: > 0 } endpoint)
        {
            _connectionString = endpoint;
            _database = "mindmap-tests";
            _client = new CosmosClient(endpoint, new DefaultAzureCredential(), options);
            _containers = new CosmosContainers(_client, new CosmosOptions(_database));
            return;
        }

        try
        {
            options.ConnectionMode = ConnectionMode.Gateway;
            options.LimitToEndpoint = true;
            _connectionString = await StartEmulatorAsync();
            _client = new CosmosClient(_connectionString, options);
            _containers = new CosmosContainers(_client, new CosmosOptions(_database));
        }
        catch (Exception exception) when (Environment.GetEnvironmentVariable("CI") is null)
        {
            // On a developer machine without a container engine. In CI this must fail.
            _unavailable = "The Cosmos DB emulator could not be started. Is Docker or WSL containers (wslc) "
                + $"running? {exception.GetType().Name}: {exception.Message}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private async Task<string> StartEmulatorAsync()
    {
        using var timeout = new CancellationTokenSource(StartTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(
            typeof(AppHost.AssemblyMarker), timeout.Token);

        builder.Services.AddLogging(logging => logging.ClearProviders());

        // Only the emulators are needed here.
        foreach (var resource in builder.Resources.Where(item => item.Name is "api" or "web").ToList())
        {
            builder.Resources.Remove(resource);
        }

        _app = await builder.BuildAsync(timeout.Token);
        await _app.StartAsync(timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("cosmos", timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(BlobDocumentStore.ContainerName, timeout.Token);
        _blobs = new BlobDocumentStore(await _app.GetConnectionStringAsync("blobs", timeout.Token));
        return await _app.GetConnectionStringAsync("cosmos", timeout.Token)
            ?? throw new InvalidOperationException("The emulator has no connection string.");
    }
}
