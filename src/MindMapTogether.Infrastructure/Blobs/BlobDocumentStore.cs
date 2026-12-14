using System.Text.Json;
using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using MindMapTogether.Application;
using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Infrastructure.Blobs;

/// <summary>
/// Files and texts in the container "documents", under tenant / map / document. The container is
/// created by the AppHost (locally) and by Bicep (in Azure).
/// </summary>
internal sealed class BlobDocumentStore : IDocumentStore
{
    public const string ContainerName = "documents";

    private const string Original = "original";
    private const string Text = "text.json";

    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();

    private readonly BlobContainerClient? _container;

    /// <param name="connection">
    /// The address of the storage account, for which DefaultAzureCredential signs in, or the
    /// connection string of the local emulator. Empty when there is no storage.
    /// </param>
    public BlobDocumentStore(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
        {
            return;
        }

        var service = Uri.TryCreate(connection, UriKind.Absolute, out var endpoint)
            ? new BlobServiceClient(endpoint, new DefaultAzureCredential())
            : new BlobServiceClient(connection);
        _container = service.GetBlobContainerClient(ContainerName);
    }

    public bool IsAvailable => _container is not null;

    private BlobContainerClient Container =>
        _container ?? throw new InvalidOperationException("The storage for documents is not configured.");

    public Task SaveOriginalAsync(
        string tenantId, string mapId, string documentId, byte[] content, CancellationToken cancellationToken) =>
        Container.GetBlobClient(PathOf(tenantId, mapId, documentId) + Original)
            .UploadAsync(new BinaryData(content), overwrite: true, cancellationToken);

    public async Task<byte[]?> GetOriginalAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        (await FindAsync(PathOf(tenantId, mapId, documentId) + Original, cancellationToken))?.ToArray();

    public Task SaveTextAsync(
        string tenantId, string mapId, string documentId, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken) =>
        Container.GetBlobClient(PathOf(tenantId, mapId, documentId) + Text)
            .UploadAsync(BinaryData.FromObjectAsJson(passages, Json), overwrite: true, cancellationToken);

    public async Task<IReadOnlyList<DocumentPassage>?> GetTextAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        (await FindAsync(PathOf(tenantId, mapId, documentId) + Text, cancellationToken))
            ?.ToObjectFromJson<List<DocumentPassage>>(Json);

    public Task DeleteAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        DeleteAllAsync(PathOf(tenantId, mapId, documentId), cancellationToken);

    public Task DeleteMapAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        DeleteAllAsync(PathOf(tenantId, mapId), cancellationToken);

    /// <summary>
    /// Always starts with the tenant. The ids come from us, but a value that could lead to another
    /// folder must never get here.
    /// </summary>
    internal static string PathOf(params ReadOnlySpan<string> ids)
    {
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
            {
                throw new ArgumentException("This id cannot be part of a path.", nameof(ids));
            }
        }

        return $"{string.Join('/', ids)}/";
    }

    private async Task<BinaryData?> FindAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return (await Container.GetBlobClient(path).DownloadContentAsync(cancellationToken)).Value.Content;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    private async Task DeleteAllAsync(string path, CancellationToken cancellationToken)
    {
        await foreach (var blob in Container.GetBlobsAsync(
            new Azure.Storage.Blobs.Models.GetBlobsOptions { Prefix = path }, cancellationToken))
        {
            await Container.GetBlobClient(blob.Name).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        }
    }
}
