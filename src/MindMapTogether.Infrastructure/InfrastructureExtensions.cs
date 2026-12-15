using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MindMapTogether.Application;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Export;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Usage;
using MindMapTogether.Infrastructure.Blobs;
using MindMapTogether.Infrastructure.Cosmos;
using MindMapTogether.Infrastructure.Export;
using MindMapTogether.Infrastructure.Foundry;
using MindMapTogether.Infrastructure.Knowledge;
using MindMapTogether.Infrastructure.Reading;

namespace MindMapTogether.Infrastructure;

public static class InfrastructureExtensions
{
    /// <summary>Name of the connection string. The AppHost sets it locally, azd sets it in Azure.</summary>
    public const string CosmosConnectionName = "cosmos";

    /// <summary>The same for the storage of documents.</summary>
    public const string BlobsConnectionName = "blobs";

    /// <summary>
    /// Adds the Cosmos DB repositories. A connection string with only an endpoint, as used in Azure,
    /// signs in with DefaultAzureCredential.
    /// </summary>
    public static TBuilder AddInfrastructure<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.AddAzureCosmosClient(CosmosConnectionName, configureClientOptions: static (_, options) => ConfigureCosmosClient(options));

        builder.Services.AddSingleton(
            new CosmosOptions(builder.Configuration["Cosmos:Database"] ?? CosmosOptions.DefaultDatabase));
        builder.Services.AddSingleton<CosmosContainers>();
        builder.Services.AddSingleton<IMapRepository, CosmosMapRepository>();
        builder.Services.AddSingleton<IOperationRepository, CosmosOperationRepository>();
        builder.Services.AddSingleton<IChatRepository, CosmosChatRepository>();
        builder.Services.AddSingleton<IRunRepository, CosmosRunRepository>();
        builder.Services.AddSingleton<IUsageRepository, CosmosUsageRepository>();
        builder.Services.AddSingleton<IDocumentRepository, CosmosDocumentRepository>();
        builder.Services.AddSingleton<IExportService, ExportService>();

        var foundry = builder.Configuration[FoundryChatModelFactory.EndpointSetting];
        builder.Services.AddSingleton<IChatModelFactory>(new FoundryChatModelFactory(foundry));
        builder.Services.AddDocumentServices(
            builder.Configuration.GetConnectionString(BlobsConnectionName), foundry,
            builder.Configuration[SearchKnowledgeService.EndpointSetting]);
        return builder;
    }

    private static void AddDocumentServices(
        this IServiceCollection services, string? blobs, string? foundry, string? search)
    {
        services.AddSingleton<IDocumentStore>(new BlobDocumentStore(blobs));
        services.AddSingleton<IDocumentReader>(
            provider => new DocumentReader(foundry, provider.GetRequiredService<IOptions<DocumentOptions>>()));
        services.AddSingleton<ILinkReader>(
            provider => new LinkReader(provider.GetRequiredService<IOptions<DocumentOptions>>()));
        if (string.IsNullOrWhiteSpace(search) || string.IsNullOrWhiteSpace(foundry))
        {
            services.AddSingleton<IKnowledgeService, NoKnowledgeService>();
        }
        else
        {
            services.AddSingleton<IKnowledgeService>(
                _ => new SearchKnowledgeService(search, new FoundryEmbedder(foundry)));
        }
    }

    internal static void ConfigureCosmosClient(CosmosClientOptions options) =>
        options.UseSystemTextJsonSerializerWithOptions = MapJson.CreateOptions();
}
