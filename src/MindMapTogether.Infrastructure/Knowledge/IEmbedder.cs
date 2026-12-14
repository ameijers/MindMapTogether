namespace MindMapTogether.Infrastructure.Knowledge;

/// <summary>Turns texts into vectors: texts about the same thing get vectors that are close together.</summary>
internal interface IEmbedder
{
    /// <summary>The length of the vectors.</summary>
    int Dimensions { get; }

    Task<Embeddings> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

internal sealed record Embeddings(IReadOnlyList<ReadOnlyMemory<float>> Vectors, long Tokens);
