using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MindMapTogether.Application;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Usage;
using MindMapTogether.Infrastructure.Cosmos;
using MindMapTogether.Infrastructure.Foundry;
using MindMapTogether.Infrastructure.Knowledge;

namespace MindMapTogether.Infrastructure;

public static class InfrastructureExtensions
{
    /// <summary>Name of the connection string. The AppHost sets it locally, azd sets it in Azure.</summary>
    public const string CosmosConnectionName = "cosmos";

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
        builder.Services.AddSingleton<IKnowledgeService, NoKnowledgeService>();

        builder.Services.AddSingleton<IChatModelFactory>(
            new FoundryChatModelFactory(builder.Configuration[FoundryChatModelFactory.EndpointSetting]));
        return builder;
    }

    internal static void ConfigureCosmosClient(CosmosClientOptions options) =>
        options.UseSystemTextJsonSerializerWithOptions = MapJson.CreateOptions();
}
