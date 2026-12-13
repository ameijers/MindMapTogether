using System.Net;
using Microsoft.Azure.Cosmos;

namespace MindMapTogether.Infrastructure.Cosmos;

internal static class CosmosQueries
{
    /// <summary>Runs a query within one partition. The key is required, so a query can never cross tenants.</summary>
    public static async Task<List<T>> QueryAsync<T>(
        this Container container, PartitionKey partitionKey, QueryDefinition query, CancellationToken cancellationToken)
    {
        using var iterator = container.GetItemQueryIterator<T>(
            query, requestOptions: new QueryRequestOptions { PartitionKey = partitionKey });

        var results = new List<T>();
        while (iterator.HasMoreResults)
        {
            results.AddRange(await iterator.ReadNextAsync(cancellationToken));
        }

        return results;
    }

    /// <summary>Reads one document; null when it does not exist.</summary>
    public static async Task<ItemResponse<T>?> FindAsync<T>(
        this Container container, string id, PartitionKey partitionKey, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await container.ReadItemAsync<T>(id, partitionKey, cancellationToken: cancellationToken);
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>A failed batch does not throw by itself.</summary>
    public static CosmosException ToException(this TransactionalBatchResponse response) => new(
        $"The transactional batch failed. {response.ErrorMessage}",
        response.StatusCode, subStatusCode: 0, response.ActivityId, response.RequestCharge);
}
