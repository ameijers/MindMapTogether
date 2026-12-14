using System.ClientModel.Primitives;
using Azure.Identity;
using MindMapTogether.Infrastructure.Knowledge;
using OpenAI;
using OpenAI.Embeddings;

// Released, but signing in without a key is still marked as "may change" (see FoundryChatModelFactory).
#pragma warning disable OPENAI001

namespace MindMapTogether.Infrastructure.Foundry;

/// <summary>The embedding model in our Foundry resource.</summary>
internal sealed class FoundryEmbedder(string endpoint) : IEmbedder
{
    public const string Deployment = "embedding-model";

    /// <summary>Per request. Our passages have at most 2,000 characters, so this stays far below the limits.</summary>
    private const int BatchSize = 64;

    private readonly EmbeddingClient _client = new OpenAIClient(
        new BearerTokenPolicy(
            new CachedCredential(new DefaultAzureCredential(), TimeProvider.System),
            FoundryChatModelFactory.TokenScope),
        new OpenAIClientOptions { Endpoint = FoundryChatModelFactory.AddressOf(endpoint) })
        .GetEmbeddingClient(Deployment);

    /// <summary>The model can give 3,072. This is a third of the storage for nearly the same result.</summary>
    public int Dimensions => 1_024;

    public async Task<Embeddings> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        var vectors = new List<ReadOnlyMemory<float>>(texts.Count);
        var tokens = 0L;
        foreach (var batch in texts.Chunk(BatchSize))
        {
            var answer = (await _client.GenerateEmbeddingsAsync(
                batch, new EmbeddingGenerationOptions { Dimensions = Dimensions }, cancellationToken)).Value;
            vectors.AddRange(answer.OrderBy(item => item.Index).Select(item => item.ToFloats()));
            tokens += answer.Usage.InputTokenCount;
        }

        return new Embeddings(vectors, tokens);
    }
}
