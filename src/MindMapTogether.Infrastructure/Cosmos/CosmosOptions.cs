namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed record CosmosOptions(string Database)
{
    public const string DefaultDatabase = "mindmap";
}
