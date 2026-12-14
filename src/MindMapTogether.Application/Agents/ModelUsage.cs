namespace MindMapTogether.Application.Agents;

/// <summary>Names for what a model reports about its tokens, besides what Microsoft.Extensions.AI has a place for.</summary>
public static class ModelUsage
{
    /// <summary>Key in the additional counts: input tokens that were stored for a next call.</summary>
    public const string CacheWriteTokens = "CacheWriteTokens";
}
