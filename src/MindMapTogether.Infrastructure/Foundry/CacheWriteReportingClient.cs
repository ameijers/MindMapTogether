using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using MindMapTogether.Application.Agents;
using OpenAI.Responses;

// The same exception as in FoundryChatModelFactory, for the types of the Responses API.
#pragma warning disable OPENAI001

namespace MindMapTogether.Infrastructure.Foundry;

/// <summary>
/// Adds the tokens that a model wrote to its cache to the usage. They cost more than other input, and
/// our models write almost all new input to the cache. Microsoft.Extensions.AI does not pass them on yet.
/// </summary>
internal sealed class CacheWriteReportingClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        Add(response.Usage, (response.RawRepresentation as ResponseResult)?.Usage);
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            if (update.Contents.OfType<UsageContent>().FirstOrDefault() is { } content)
            {
                Add(content.Details, (update.RawRepresentation as StreamingResponseCompletedUpdate)?.Response?.Usage);
            }

            yield return update;
        }
    }

    internal static void Add(UsageDetails? usage, ResponseTokenUsage? reported)
    {
        if (usage is not null && reported?.InputTokenDetails?.CacheWriteTokenCount is > 0 and var count)
        {
            (usage.AdditionalCounts ??= [])[ModelUsage.CacheWriteTokens] = count;
        }
    }
}
