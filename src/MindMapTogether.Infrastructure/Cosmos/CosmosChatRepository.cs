using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Azure.Cosmos;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Chat;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosChatRepository(CosmosContainers containers) : IChatRepository
{
    public async Task<ChatMessage> AddAsync(string tenantId, ChatMessage message, CancellationToken cancellationToken)
    {
        if (message.TenantId != tenantId)
        {
            throw new ArgumentException("The message must belong to this tenant.", nameof(message));
        }

        var key = CosmosContainers.MapKey(tenantId, message.MapId);
        var document = new ChatMessageDocument(
            DocumentId(message), tenantId, message.MapId, ChatMessageDocument.TypeName, message.Id, message);
        try
        {
            await containers.MapContent.CreateItemAsync(document, key, cancellationToken: cancellationToken);
            return message;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            var earlier = await containers.MapContent.ReadItemAsync<ChatMessageDocument>(
                document.Id, key, cancellationToken: cancellationToken);
            return earlier.Resource.Message;
        }
    }

    public async Task<IReadOnlyList<ChatMessage>> GetLatestAsync(
        string tenantId, string mapId, string? before, int maxCount, CancellationToken cancellationToken)
    {
        // Message ids are version 7 GUIDs, so their order is the order in which they were sent.
        var query = new QueryDefinition(
            "SELECT VALUE c.message FROM c "
            + "WHERE c.tenantId = @tenantId AND c.mapId = @mapId AND c.type = @type "
            + (before is null ? string.Empty : "AND c.messageId < @before ")
            + "ORDER BY c.messageId DESC OFFSET 0 LIMIT @maxCount")
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@mapId", mapId)
            .WithParameter("@type", ChatMessageDocument.TypeName)
            .WithParameter("@maxCount", maxCount);
        if (before is not null)
        {
            query.WithParameter("@before", before);
        }

        var messages = await containers.MapContent.QueryAsync<ChatMessage>(
            CosmosContainers.MapKey(tenantId, mapId), query, cancellationToken);
        messages.Reverse();
        return messages;
    }

    /// <summary>The same message from the same author always gets the same id, so it is stored once.</summary>
    private static string DocumentId(ChatMessage message)
    {
        if (message.ClientMessageId is null)
        {
            return $"message-{message.Id}";
        }

        var sender = $"{message.Author.Kind}\n{message.Author.Id}\n{message.ClientMessageId}";
        return $"message-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sender)))}";
    }
}
