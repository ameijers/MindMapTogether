using System.ClientModel.Primitives;
using Azure.Identity;
using Microsoft.Extensions.AI;
using MindMapTogether.Application.Agents;
using OpenAI;
using OpenAI.Responses;

// The packages are released, but these parts of them are marked as "may still change": signing in
// without a key and the Responses API (OPENAI001), and not storing answers (MAAI001). Microsoft
// documents exactly this for Foundry, and it is all in this one file.
#pragma warning disable OPENAI001, MAAI001

namespace MindMapTogether.Infrastructure.Foundry;

/// <summary>
/// Chat clients for the model deployments of one Foundry resource, through its v1 address and the
/// Responses API: the only one with which our models can use tools.
/// </summary>
internal sealed class FoundryChatModelFactory : IChatModelFactory
{
    /// <summary>The endpoint of the Foundry resource; empty means no agents.</summary>
    public const string EndpointSetting = "Foundry:Endpoint";

    internal const string TokenScope = "https://ai.azure.com/.default";

    private readonly ResponsesClient? _client;

    public FoundryChatModelFactory(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return;
        }

        var client = new OpenAIClient(
            new BearerTokenPolicy(
                new CachedCredential(new DefaultAzureCredential(), TimeProvider.System), TokenScope),
            new OpenAIClientOptions { Endpoint = AddressOf(endpoint) });
        _client = client.GetResponsesClient();
    }

    public bool IsAvailable => _client is not null;

    internal static Uri AddressOf(string endpoint) => new($"{endpoint.TrimEnd('/')}/openai/v1/");

    /// <summary>
    /// The service does not keep the conversations: without this, it stores every answer for 30 days.
    /// The thoughts of a reasoning model then travel along with the conversation, encrypted.
    /// </summary>
    public IChatClient Create(string deployment) =>
        new CacheWriteReportingClient(
            (_client ?? throw new InvalidOperationException($"{EndpointSetting} is not configured."))
                .AsIChatClientWithStoredOutputDisabled(deployment));
}
