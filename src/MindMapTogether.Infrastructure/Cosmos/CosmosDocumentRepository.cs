using System.Net;
using Microsoft.Azure.Cosmos;
using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Infrastructure.Cosmos;

internal sealed class CosmosDocumentRepository(CosmosContainers containers) : IDocumentRepository
{
    public async Task<IReadOnlyList<DocumentInfo>> ListAsync(
        string tenantId, string mapId, CancellationToken cancellationToken)
    {
        var query = new QueryDefinition(
            "SELECT VALUE c.document FROM c WHERE c.tenantId = @tenantId AND c.mapId = @mapId AND c.type = @type")
            .WithParameter("@tenantId", tenantId)
            .WithParameter("@mapId", mapId)
            .WithParameter("@type", AddedDocument.TypeName);
        var found = await containers.MapContent.QueryAsync<DocumentInfo>(
            CosmosContainers.MapKey(tenantId, mapId), query, cancellationToken);

        // Ids are version 7 GUIDs, so their order is the order in which the documents were added.
        return [.. found.OrderBy(document => document.Id, StringComparer.Ordinal)];
    }

    public async Task<DocumentInfo?> GetAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        CosmosContainers.IsValidId(documentId)
            ? (await containers.MapContent.FindAsync<AddedDocument>(
                AddedDocument.DocumentId(documentId), CosmosContainers.MapKey(tenantId, mapId), cancellationToken))
                ?.Resource.Document
            : null;

    public Task AddAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken) =>
        containers.MapContent.CreateItemAsync(
            Wrap(tenantId, document), CosmosContainers.MapKey(tenantId, document.MapId),
            cancellationToken: cancellationToken);

    public async Task<bool> UpdateAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken)
    {
        try
        {
            await containers.MapContent.ReplaceItemAsync(
                Wrap(tenantId, document), AddedDocument.DocumentId(document.Id),
                CosmosContainers.MapKey(tenantId, document.MapId), cancellationToken: cancellationToken);
            return true;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task<bool> DeleteAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (!CosmosContainers.IsValidId(documentId))
        {
            return false;
        }

        try
        {
            await containers.MapContent.DeleteItemAsync<AddedDocument>(
                AddedDocument.DocumentId(documentId), CosmosContainers.MapKey(tenantId, mapId),
                cancellationToken: cancellationToken);
            return true;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    private static AddedDocument Wrap(string tenantId, DocumentInfo document) =>
        document.TenantId == tenantId
            ? new AddedDocument(
                AddedDocument.DocumentId(document.Id), tenantId, document.MapId, AddedDocument.TypeName, document)
            : throw new ArgumentException("The document must belong to this tenant.", nameof(document));
}
