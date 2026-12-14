using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using MindMapTogether.Application.Agents;
using MindMapTogether.Infrastructure.Foundry;
using OpenAI.Responses;

// The same exception as in FoundryChatModelFactory, for the types of the Responses API.
#pragma warning disable OPENAI001

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>What a model wrote to its cache costs extra, so it must not get lost.</summary>
public sealed class CacheWriteReportingClientTests
{
    [Theory]
    [InlineData("""{"input_tokens":10,"input_tokens_details":{"cached_tokens":2,"cache_write_tokens":7},"output_tokens":1,"output_tokens_details":{"reasoning_tokens":0},"total_tokens":11}""", 7)]
    [InlineData("""{"input_tokens":10,"input_tokens_details":{"cached_tokens":2,"cache_write_tokens":0},"output_tokens":1,"output_tokens_details":{"reasoning_tokens":0},"total_tokens":11}""", null)]
    [InlineData("""{"input_tokens":10,"output_tokens":1,"total_tokens":11}""", null)]
    public void Tokens_that_were_written_to_the_cache_are_passed_on(string json, int? expected)
    {
        var usage = new UsageDetails { InputTokenCount = 10 };

        CacheWriteReportingClient.Add(usage, ModelReaderWriter.Read<ResponseTokenUsage>(BinaryData.FromString(json)));

        long? found = usage.AdditionalCounts?.TryGetValue(ModelUsage.CacheWriteTokens, out var count) == true ? count : null;
        found.ShouldBe(expected);
    }
}
