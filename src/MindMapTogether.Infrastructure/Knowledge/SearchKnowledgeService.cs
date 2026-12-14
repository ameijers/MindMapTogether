using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Core.Serialization;
using Azure.Identity;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using MindMapTogether.Application;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Infrastructure.Foundry;

namespace MindMapTogether.Infrastructure.Knowledge;

/// <summary>
/// Searches with Azure AI Search, on words and on meaning together. There is one index for all maps,
/// so every query and every removal has the filter of <see cref="FilterOf"/>.
/// </summary>
internal sealed class SearchKnowledgeService : IKnowledgeService, IDisposable
{
    /// <summary>The endpoint of the search service; empty means no documents.</summary>
    public const string EndpointSetting = "Search:Endpoint";

    private const string IndexName = "passages";
    private const string VectorProfile = "vectors";
    private const string VectorAlgorithm = "hnsw";
    private const string VectorCompression = "scalar";

    private const int UploadBatchSize = 200;
    private const int DeleteBatchSize = 1_000;

    /// <summary>How many passages the search on meaning brings in, before the two results are combined.</summary>
    private const int NearestNeighbours = 50;

    private readonly IEmbedder _embedder;
    private readonly SearchIndexClient _indexes;
    private readonly SearchClient _search;
    private readonly SemaphoreSlim _creating = new(1);
    private volatile bool _isCreated;

    public SearchKnowledgeService(string endpoint, IEmbedder embedder)
        : this(endpoint, embedder, new CachedCredential(new DefaultAzureCredential(), TimeProvider.System), transport: null)
    {
    }

    /// <param name="transport">Lets a test see the requests; null for the real service.</param>
    internal SearchKnowledgeService(
        string endpoint, IEmbedder embedder, TokenCredential credential, HttpPipelineTransport? transport)
    {
        _embedder = embedder;
        var options = new SearchClientOptions { Serializer = new JsonObjectSerializer(MapJson.CreateOptions()) };
        options.Transport = transport ?? options.Transport;
        _indexes = new SearchIndexClient(new Uri(endpoint), credential, options);
        _search = _indexes.GetSearchClient(IndexName);
    }

    public bool IsAvailable => true;

    public async Task<long> IndexAsync(
        string tenantId, DocumentInfo document, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken)
    {
        if (document.TenantId != tenantId)
        {
            throw new ArgumentException("The document must belong to this tenant.", nameof(document));
        }

        await EnsureIndexAsync(cancellationToken);
        var embeddings = await _embedder.EmbedAsync([.. passages.Select(TextToEmbed)], cancellationToken);
        var entries = passages.Select((passage, i) => ToEntry(document, passage, i + 1, embeddings.Vectors[i]));
        foreach (var batch in entries.Chunk(UploadBatchSize))
        {
            await _search.MergeOrUploadDocumentsAsync(
                batch, new IndexDocumentsOptions { ThrowOnAnyError = true }, cancellationToken);
        }

        // An earlier version of the document can have had more passages.
        await RemoveAsync(
            $"{FilterOf(tenantId, document.MapId, document.Id)} and number gt {passages.Count}", cancellationToken);
        return embeddings.Tokens;

        string TextToEmbed(DocumentPassage passage) =>
            string.Join('\n', new[] { document.Title, passage.Section, passage.Text }.OfType<string>());
    }

    public Task RemoveDocumentAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken) =>
        RemoveAsync(FilterOf(tenantId, mapId, documentId), cancellationToken);

    public Task RemoveMapAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        RemoveAsync(FilterOf(tenantId, mapId), cancellationToken);

    public async Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken)
    {
        await EnsureIndexAsync(cancellationToken);
        var embeddings = await _embedder.EmbedAsync([query], cancellationToken);
        var options = new SearchOptions
        {
            Filter = FilterOf(tenantId, mapId),
            Size = maxCount,
            VectorSearch = new VectorSearchOptions
            {
                FilterMode = VectorFilterMode.PreFilter,
                Queries =
                {
                    new VectorizedQuery(embeddings.Vectors[0])
                    {
                        KNearestNeighborsCount = NearestNeighbours,
                        Fields = { Field(nameof(SearchPassage.Vector)) },
                    },
                },
            },
        };
        foreach (var name in (string[])
        [
            nameof(SearchPassage.Id), nameof(SearchPassage.TenantId), nameof(SearchPassage.MapId),
            nameof(SearchPassage.DocumentId), nameof(SearchPassage.PassageId), nameof(SearchPassage.Number),
            nameof(SearchPassage.Kind), nameof(SearchPassage.Title), nameof(SearchPassage.Url),
            nameof(SearchPassage.Location), nameof(SearchPassage.Section), nameof(SearchPassage.Text),
        ])
        {
            options.Select.Add(Field(name));
        }

        var results = new List<KnowledgePassage>();
        SearchResults<SearchPassage> found = await _search.SearchAsync<SearchPassage>(query, options, cancellationToken);
        await foreach (var result in found.GetResultsAsync().WithCancellation(cancellationToken))
        {
            // The filter already guarantees this. It costs nothing to never depend on one line.
            if (result.Document.TenantId == tenantId && result.Document.MapId == mapId)
            {
                results.Add(ToKnowledge(result.Document));
            }
        }

        return results;
    }

    public void Dispose() => _creating.Dispose();

    /// <summary>Always contains the tenant and the map. Puts the values in safely, whatever is in them.</summary>
    internal static string FilterOf(string tenantId, string mapId, string? documentId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapId);
        return documentId is null
            ? SearchFilter.Create($"tenantId eq {tenantId} and mapId eq {mapId}")
            : SearchFilter.Create($"tenantId eq {tenantId} and mapId eq {mapId} and documentId eq {documentId}");
    }

    internal static SearchPassage ToEntry(
        DocumentInfo document, DocumentPassage passage, int number, ReadOnlyMemory<float> vector)
    {
        var source = KnowledgePassage.From(document, passage).Source;
        return new SearchPassage(
            $"{document.Id}-{number}", document.TenantId, document.MapId, document.Id, passage.Id, number,
            source.Kind.ToString(), document.Title, document.Url, source.Location, passage.Section, passage.Text, vector);
    }

    internal static KnowledgePassage ToKnowledge(SearchPassage entry) => new(
        entry.Text,
        new SourceRef(
            Enum.Parse<SourceKind>(entry.Kind), entry.DocumentId, entry.Title, entry.Location,
            KnowledgePassage.Shorten(entry.Text), entry.Url, entry.PassageId));

    private async Task RemoveAsync(string filter, CancellationToken cancellationToken)
    {
        await EnsureIndexAsync(cancellationToken);
        var options = new SearchOptions { Filter = filter, Size = DeleteBatchSize, Select = { Field(nameof(SearchPassage.Id)) } };
        var ids = new List<string>();
        SearchResults<SearchDocument> found = await _search.SearchAsync<SearchDocument>("*", options, cancellationToken);
        await foreach (var result in found.GetResultsAsync().WithCancellation(cancellationToken))
        {
            ids.Add(result.Document.GetString(Field(nameof(SearchPassage.Id))));
        }

        foreach (var batch in ids.Chunk(DeleteBatchSize))
        {
            await _search.DeleteDocumentsAsync(
                Field(nameof(SearchPassage.Id)), batch, new IndexDocumentsOptions { ThrowOnAnyError = true },
                cancellationToken);
        }
    }

    /// <summary>Creates the index the first time, and adds fields that are new in this version.</summary>
    private async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        if (_isCreated)
        {
            return;
        }

        await _creating.WaitAsync(cancellationToken);
        try
        {
            if (!_isCreated)
            {
                await _indexes.CreateOrUpdateIndexAsync(
                    DefineIndex(_embedder.Dimensions), allowIndexDowntime: false, onlyIfUnchanged: false,
                    cancellationToken);
                _isCreated = true;
            }
        }
        finally
        {
            _creating.Release();
        }
    }

    /// <summary>Small where possible, because the size of the index is what the storage costs.</summary>
    internal static SearchIndex DefineIndex(int dimensions) => new(IndexName)
    {
        Fields =
        {
            new SimpleField(Field(nameof(SearchPassage.Id)), SearchFieldDataType.String) { IsKey = true },
            new SimpleField(Field(nameof(SearchPassage.TenantId)), SearchFieldDataType.String) { IsFilterable = true },
            new SimpleField(Field(nameof(SearchPassage.MapId)), SearchFieldDataType.String) { IsFilterable = true },
            new SimpleField(Field(nameof(SearchPassage.DocumentId)), SearchFieldDataType.String) { IsFilterable = true },
            new SimpleField(Field(nameof(SearchPassage.PassageId)), SearchFieldDataType.String),
            new SimpleField(Field(nameof(SearchPassage.Number)), SearchFieldDataType.Int32) { IsFilterable = true },
            new SimpleField(Field(nameof(SearchPassage.Kind)), SearchFieldDataType.String),
            new SearchableField(Field(nameof(SearchPassage.Title))),
            new SimpleField(Field(nameof(SearchPassage.Url)), SearchFieldDataType.String),
            new SimpleField(Field(nameof(SearchPassage.Location)), SearchFieldDataType.String),
            new SearchableField(Field(nameof(SearchPassage.Section))),
            new SearchableField(Field(nameof(SearchPassage.Text))),
            new VectorSearchField(Field(nameof(SearchPassage.Vector)), dimensions, VectorProfile)
            {
                IsHidden = true, IsStored = false,
            },
        },
        VectorSearch = new VectorSearch
        {
            Algorithms = { new HnswAlgorithmConfiguration(VectorAlgorithm) },
            Compressions = { new ScalarQuantizationCompression(VectorCompression) },
            Profiles =
            {
                new VectorSearchProfile(VectorProfile, VectorAlgorithm) { CompressionName = VectorCompression },
            },
        },
    };

    private static string Field(string property) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(property);
}
